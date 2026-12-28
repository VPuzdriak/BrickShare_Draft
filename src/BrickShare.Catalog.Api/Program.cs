using System.Text.Json;

using BrickShare.Catalog.Api.LegoSets;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddSingleton<LegoSetStore>();

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapLegoSetEndpoints();

await app.RunAsync();