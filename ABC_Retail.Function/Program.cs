using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Files.Shares;
using Azure.Storage.Queues;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;

var builder = FunctionsApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

builder.ConfigureFunctionsWebApplication();

// Application Insights 
builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

// Storage connection (from Environment or config)
var storageConn = Environment.GetEnvironmentVariable("AzureStorage")
               ?? builder.Configuration["AzureStorage"]
               ?? throw new InvalidOperationException("AzureStorage not configured.");

// Register storage clients as singletons
builder.Services.AddSingleton(sp => new BlobServiceClient(storageConn));
builder.Services.AddSingleton(sp => new TableServiceClient(storageConn));
builder.Services.AddSingleton(sp => new QueueServiceClient(storageConn));
builder.Services.AddSingleton(sp => new ShareServiceClient(storageConn));

var app = builder.Build();
app.Run();
