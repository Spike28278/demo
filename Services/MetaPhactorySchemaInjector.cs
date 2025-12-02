using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using VDS.RDF;
using VDS.RDF.Parsing;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.IO;

namespace Demo.Services
{
    public class MetaPhactorySchemaInjector : IDocumentFilter
    {
        private readonly IConfiguration _config;

        public MetaPhactorySchemaInjector(IConfiguration config)
        {
            _config = config;
        }

        public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
        {
            try
            {
                // Ensure Components and Schemas are initialized
                swaggerDoc.Components ??= new OpenApiComponents();
                swaggerDoc.Components.Schemas ??= new Dictionary<string, OpenApiSchema>();

                // Load the RDF Graph from Metaphactory SPARQL endpoint
                IGraph g = LoadShaclFromMetaphactory();
                
                if (g == null || g.Triples.Count == 0)
                {
                    Console.WriteLine("Error: No SHACL shapes retrieved from Metaphactory.");
                    // STRICT MODE: No fallback to local file. 
                    // We want to ensure we are using the live query.
                    return;
                }

                // 2. Define namespaces for easier querying
                INamespaceMapper ns = g.NamespaceMap;
                ns.AddNamespace("sh", new Uri("http://www.w3.org/ns/shacl#"));
                ns.AddNamespace("xsd", new Uri("http://www.w3.org/2001/XMLSchema#"));
                
                // 3. Find all Nodes that are of type sh:NodeShape
                var typeUri = g.CreateUriNode(new Uri("http://www.w3.org/1999/02/22-rdf-syntax-ns#type"));
                var nodeShapeUri = g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#NodeShape"));
                var shapes = g.GetTriplesWithPredicateObject(typeUri, nodeShapeUri)
                    .Select(t => t.Subject).ToList();



                foreach (var shapeNode in shapes)
                {
                    // Try to get the target class (e.g., ex:Author) to name our Schema
                    var targetClassNode = g.GetTriplesWithSubjectPredicate(shapeNode, g.CreateUriNode("sh:targetClass")).FirstOrDefault()?.Object as IUriNode;
                    var schemaName = GetNameFromUri(targetClassNode?.Uri) ?? GetNameFromUri((shapeNode as IUriNode)?.Uri);



                    if (string.IsNullOrEmpty(schemaName)) continue;

                    var schema = new OpenApiSchema
                    {
                        Type = "object",
                        Properties = new Dictionary<string, OpenApiSchema>(),
                        Required = new HashSet<string>()
                    };

                    // --- SEMANTIC LINKING (CLASS LEVEL) ---
                    if (targetClassNode != null)
                    {
                        // "x-esdm" points to the Ontology Class URI
                        schema.Extensions.Add("x-esdm", new OpenApiString(targetClassNode.Uri.ToString()));
                    }

                    // Add JSON-LD Identity fields so the data is self-describing
                    var idSchema = new OpenApiSchema 
                    { 
                        Type = "string", 
                        Description = "The unique Semantic Identifier (URI) of this resource." 
                    };
                    // Hint for NSwag to name this property 'Uri' instead of 'Id' to avoid conflict
                    idSchema.Extensions.Add("x-csharp-property-name", new OpenApiString("Uri"));
                    
                    schema.Properties.Add("@id", idSchema);
                    schema.Properties.Add("@type", new OpenApiSchema 
                    { 
                        Type = "string", 
                        Description = "The Semantic Type (Class) of this resource.",
                        Default = new OpenApiString(targetClassNode?.Uri.ToString())
                    });

                    // 4. Find all properties for this shape
                    var propertyNodes = g.GetTriplesWithSubjectPredicate(shapeNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#property")))
                                         .Select(t => t.Object)
                                         .ToList();
                    


                    foreach (var propNode in propertyNodes)
                    {
                        var pathNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#path"))).FirstOrDefault()?.Object as IUriNode;
                        var dataTypeNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#datatype"))).FirstOrDefault()?.Object as IUriNode;
                        var nodeShapeNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#node"))).FirstOrDefault()?.Object as IUriNode;
                        var descNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#description"))).FirstOrDefault()?.Object as ILiteralNode;
                        var minCountNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#minCount"))).FirstOrDefault()?.Object as ILiteralNode;

                        if (pathNode == null) 
                        {

                             continue;
                        }

                        var fieldName = GetNameFromUri(pathNode.Uri);
                        // Avoid collision with @id which maps to Id in C#
                        if (fieldName == "id") fieldName = "identifier";
                        

                        
                        // DEBUG: Log ALL triples for this property node to see what we actually have
                        var allPropTriples = g.GetTriplesWithSubject(propNode);
                        foreach (var t in allPropTriples)
                        {

                        }

                        var maxCountNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#maxCount"))).FirstOrDefault()?.Object as ILiteralNode;
                        var classNode = g.GetTriplesWithSubjectPredicate(propNode, g.CreateUriNode(new Uri("http://www.w3.org/ns/shacl#class"))).FirstOrDefault()?.Object as IUriNode;

                        OpenApiSchema propertySchema;
                        bool isArray = true; // Default to array (0..*)
                        if (maxCountNode != null && int.TryParse(maxCountNode.Value, out int max) && max == 1)
                        {
                            isArray = false;
                        }

                        OpenApiSchema itemSchema;

                        // Check if this property references another shape (nested object)
                        if (nodeShapeNode != null)
                        {
                            var nestedSchemaName = GetNameFromUri(nodeShapeNode.Uri);
                            itemSchema = new OpenApiSchema
                            {
                                Reference = new OpenApiReference
                                {
                                    Type = ReferenceType.Schema,
                                    Id = nestedSchemaName
                                }
                            };
                        }
                        else if (classNode != null)
                        {
                            var nestedSchemaName = GetNameFromUri(classNode.Uri);
                            itemSchema = new OpenApiSchema
                            {
                                Reference = new OpenApiReference
                                {
                                    Type = ReferenceType.Schema,
                                    Id = nestedSchemaName
                                }
                            };
                        }
                        else
                        {
                            itemSchema = MapXsdToOpenApi(dataTypeNode?.Uri);
                        }

                        if (isArray)
                        {
                            propertySchema = new OpenApiSchema
                            {
                                Type = "array",
                                Items = itemSchema
                            };
                        }
                        else
                        {
                            propertySchema = itemSchema;
                        }

                        if (descNode != null) propertySchema.Description = descNode.Value;

                        // --- SEMANTIC LINKING (PROPERTY LEVEL) ---
                        // "x-esdm" points to the Ontology Property URI
                        propertySchema.Extensions.Add("x-esdm", new OpenApiString(pathNode.Uri.ToString()));
                        
                        if (!schema.Properties.ContainsKey(fieldName))
                        {
                            schema.Properties.Add(fieldName, propertySchema);

                            if (minCountNode != null && int.TryParse(minCountNode.Value, out int min) && min > 0)
                            {
                                schema.Required.Add(fieldName);
                            }
                        }
                        else
                        {

                        }
                    }

                    // Inject the finished schema into Swagger
                    swaggerDoc.Components.Schemas[schemaName] = schema;

                }

                // 5. Fix Broken References (Stub Generation)
                // Find all references in the generated schemas that point to non-existent schemas
                var existingSchemas = swaggerDoc.Components.Schemas.Keys.ToHashSet();
                var missingSchemas = new HashSet<string>();

                foreach (var schema in swaggerDoc.Components.Schemas.Values)
                {
                    foreach (var prop in schema.Properties.Values)
                    {
                        if (prop.Reference != null && !existingSchemas.Contains(prop.Reference.Id))
                        {
                            missingSchemas.Add(prop.Reference.Id);
                        }
                        else if (prop.Type == "array" && prop.Items?.Reference != null && !existingSchemas.Contains(prop.Items.Reference.Id))
                        {
                            missingSchemas.Add(prop.Items.Reference.Id);
                        }
                    }
                }

                // Create Stubs for missing schemas
                foreach (var missing in missingSchemas)
                {
                    Console.WriteLine($"Generating Stub Schema for missing reference: {missing}");
                    var stubSchema = new OpenApiSchema
                    {
                        Type = "object",
                        Description = $"Stub schema for {missing} (External or undefined shape)",
                        Properties = new Dictionary<string, OpenApiSchema>
                        {
                            ["@id"] = new OpenApiSchema { Type = "string" },
                            ["@type"] = new OpenApiSchema { Type = "string", Default = new OpenApiString(missing) },
                            ["label"] = new OpenApiSchema { Type = "string" } // Common property for stubs
                        }
                    };
                    swaggerDoc.Components.Schemas[missing] = stubSchema;
                }
            }
            catch (Exception ex)
            {
                // Log the error but don't fail the swagger generation
                Console.WriteLine($"Error loading SHACL shapes: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
            }
        }

        private IGraph LoadShaclFromMetaphactory()
        {
            try
            {
                var baseUrl = _config["Metaphactory:Url"];
                var endpoint = _config["Metaphactory:SparqlEndpoint"];
                var username = _config["Metaphactory:Username"];
                var password = _config["Metaphactory:Password"];

                if (string.IsNullOrEmpty(baseUrl)) 
                {
                    Console.WriteLine("Metaphactory URL is not configured.");
                    return null;
                }

                // SPARQL CONSTRUCT query to retrieve all SHACL shapes from Metaphactory
                // Updated to search ALL named graphs using GRAPH ?g
                // Read the list of graphs to compose
                var graphComposition = _config.GetSection("Metaphactory:GraphComposition").Get<string[]>();
                
                string graphFilter = "";
                if (graphComposition != null && graphComposition.Length > 0)
                {
                    // Construct SPARQL VALUES clause: VALUES ?g { <uri1> <uri2> }
                    var uriList = string.Join(" ", graphComposition.Select(uri => $"<{uri}>"));
                    graphFilter = $"VALUES ?g {{ {uriList} }}";
                }

                // SPARQL CONSTRUCT query to retrieve all SHACL shapes from Metaphactory
                var sparqlQuery = $@"
                    PREFIX sh: <http://www.w3.org/ns/shacl#>
                    PREFIX ex: <http://example.org/>
                    
                    CONSTRUCT {{
                        ?s ?p ?o .
                        ?shape sh:property ?property .
                        ?property ?propPred ?propObj .
                    }}
                    WHERE {{
                        {graphFilter}
                        GRAPH ?g {{
                            {{
                                ?s a sh:NodeShape .
                                ?s ?p ?o .
                            }}
                            UNION
                            {{
                                ?shape a sh:NodeShape .
                                ?shape sh:property ?property .
                                ?property ?propPred ?propObj .
                            }}
                        }}
                    }}
                ";

                using var httpClient = new HttpClient();
                httpClient.Timeout = TimeSpan.FromSeconds(10);
                
                // Add Basic Authentication
                var byteArray = System.Text.Encoding.ASCII.GetBytes($"{username}:{password}");
                httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(byteArray));
                
                var requestContent = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("query", sparqlQuery)
                });

                var response = httpClient.PostAsync($"{baseUrl}{endpoint}", requestContent).Result;
                
                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"Failed to query Metaphactory SPARQL endpoint: {response.StatusCode}");
                    return null;
                }

                var ttlContent = response.Content.ReadAsStringAsync().Result;
                

                
                if (string.IsNullOrWhiteSpace(ttlContent))
                {
                    Console.WriteLine("Empty response from Metaphactory SPARQL endpoint");
                    return null;
                }

                Console.WriteLine($"Successfully retrieved SHACL shapes from Metaphactory ({ttlContent.Length} characters)");

                // Parse the Turtle response into an RDF graph
                var graph = new Graph();
                var parser = new TurtleParser();
                
                using var reader = new System.IO.StringReader(ttlContent);
                parser.Load(graph, reader);
                
                Console.WriteLine($"Loaded {graph.Triples.Count} triples from Metaphactory");
                
                return graph;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"HTTP error connecting to Metaphactory: {ex.Message}");
                return null;
            }
            catch (TaskCanceledException ex)
            {
                Console.WriteLine($"Timeout connecting to Metaphactory: {ex.Message}");
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading SHACL from Metaphactory: {ex.Message}");
                return null;
            }
        }


        private string? GetNameFromUri(Uri? uri)
        {
            if (uri == null) return null;
            var name = !string.IsNullOrEmpty(uri.Fragment) ? uri.Fragment.Trim('#') : uri.Segments.Last();
            
            // Remove "Shape" suffix if present for cleaner schema names
            if (name.EndsWith("Shape", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 5);
            }
            
            return name;
        }

        private OpenApiSchema MapXsdToOpenApi(Uri? xsdType)
        {
            if (xsdType == null) return new OpenApiSchema { Type = "string" };

            var typeStr = xsdType.ToString();
            
            if (typeStr.EndsWith("integer") || typeStr.EndsWith("int"))
                return new OpenApiSchema { Type = "integer", Format = "int32" };
                
            if (typeStr.EndsWith("date"))
                return new OpenApiSchema { Type = "string", Format = "date" };
                
            if (typeStr.EndsWith("dateTime"))
                return new OpenApiSchema { Type = "string", Format = "date-time" };
                
            if (typeStr.EndsWith("boolean"))
                return new OpenApiSchema { Type = "boolean" };

            return new OpenApiSchema { Type = "string" };
        }
    }
}
