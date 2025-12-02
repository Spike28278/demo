using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using Demo.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Demo.Services
{
    public class SchemaLinkingOperationFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            try
            {
                var attr = context.MethodInfo.GetCustomAttributes(true)
                    .OfType<MetaPhactoryResponseAttribute>()
                    .FirstOrDefault();

                // Ensure we have a 200 response to modify
                if (!operation.Responses.ContainsKey("200"))
                {
                    operation.Responses.Add("200", new OpenApiResponse { Description = "Success" });
                }

                if (attr != null)
                {
                    var response = operation.Responses["200"];
                    response.Content ??= new Dictionary<string, OpenApiMediaType>();
                    
                    if (!response.Content.ContainsKey("application/json"))
                    {
                        response.Content["application/json"] = new OpenApiMediaType();
                    }
                    
                    // Link the schema
                    response.Content["application/json"].Schema = new OpenApiSchema
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.Schema,
                            Id = attr.SchemaName
                        }
                    };
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in SchemaLinkingOperationFilter: {ex.Message}");
            }
        }
    }
}
