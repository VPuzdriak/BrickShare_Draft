using System.Text.Json;

using BrickShare.Catalog.Api.LegoSets;
using BrickShare.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddSingleton<LegoSetStore>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.MapLegoSetEndpoints();

await app.RunAsync();