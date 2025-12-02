using Demo.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// Register the injector so it can be injected into the Controller for testing
// and resolved by SwaggerGen (which supports DI for filters)
builder.Services.AddTransient<MetaPhactorySchemaInjector>();

builder.Services.AddSwaggerGen(c =>
{
    // Filter 1: Parse SHACL files and inject them as Schemas with Semantic Links
    c.DocumentFilter<MetaPhactorySchemaInjector>();
    
    // Filter 2: Link Controller actions to those injected Schemas
    c.OperationFilter<SchemaLinkingOperationFilter>();
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();

app.Run();
