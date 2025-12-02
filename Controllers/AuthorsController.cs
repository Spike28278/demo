using Microsoft.AspNetCore.Mvc;
using Demo.Attributes;
using Demo.Services;
using VDS.RDF;
using System;
using System.Text;
using System.Reflection;
using System.Collections.Generic;

namespace Demo.Controllers
{
    // The Controller (No C# Models!)
    [ApiController]
    [Route("[controller]")]
    public class AuthorsController : ControllerBase
    {
        [HttpGet]
        [MetaPhactoryResponse("Laureate")] 
        [Produces("application/json")]
        [ProducesResponseType(typeof(IEnumerable<Demo.Models.Laureate>), 200)]
        public IActionResult GetAuthors()
        {
            var laureates = new List<Demo.Models.Laureate>
            {
                new Demo.Models.Laureate
                {
                    Id = "http://data.nobelprize.org/resource/laureate/1",
                    Type = "http://data.nobelprize.org/terms/Laureate",
                    Name = "Marie Curie",
                    NobelPrize = new List<Demo.Models.NobelPrize>
                    {
                        new Demo.Models.NobelPrize
                        {
                            Type = "http://data.nobelprize.org/terms/NobelPrize",
                            Category = new Demo.Models.Category
                            {
                                Id = "http://data.nobelprize.org/terms/Physics",
                                Label = "Physics"
                            }
                        },
                        new Demo.Models.NobelPrize
                        {
                            Type = "http://data.nobelprize.org/terms/NobelPrize",
                            Category = new Demo.Models.Category
                            {
                                Id = "http://data.nobelprize.org/terms/Chemistry",
                                Label = "Chemistry"
                            }
                        }
                    }
                },
                new Demo.Models.Laureate
                {
                    Id = "http://data.nobelprize.org/resource/laureate/2",
                    Type = "http://data.nobelprize.org/terms/Laureate",
                    Name = "Albert Einstein",
                    NobelPrize = new List<Demo.Models.NobelPrize>
                    {
                        new Demo.Models.NobelPrize
                        {
                            Type = "http://data.nobelprize.org/terms/NobelPrize",
                            Category = new Demo.Models.Category
                            {
                                Id = "http://data.nobelprize.org/terms/Physics",
                                Label = "Physics"
                            }
                        }
                    }
                }
            };

            return Ok(laureates);
        }
        
        [HttpGet("test-metaphactory")]
        [Produces("text/plain")]
        public IActionResult TestMetaphactory([FromServices] MetaPhactorySchemaInjector injector)
        {
            try
            {
                var testMethod = typeof(MetaPhactorySchemaInjector).GetMethod("LoadShaclFromMetaphactory", 
                    BindingFlags.NonPublic | BindingFlags.Instance);
                
                var graph = testMethod?.Invoke(injector, null) as IGraph;
                
                if (graph == null)
                {
                    return Content("Failed to retrieve SHACL shapes from Metaphactory. Check console for errors.");
                }
                
                var sb = new StringBuilder();
                sb.AppendLine($"Successfully retrieved {graph.Triples.Count} triples from Metaphactory!");
                sb.AppendLine("--- ALL TRIPLES ---");
                foreach (var t in graph.Triples)
                {
                    sb.AppendLine(t.ToString());
                }
                
                return Content(sb.ToString());
            }
            catch (Exception ex)
            {
                return Content($"Error: {ex.Message}\n\nStack: {ex.StackTrace}");
            }
        }
    }
}
