using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Azure.Search.Documents;
using Microsoft.Azure.Cosmos;
using StackExchange.Redis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Agents.AI;
using Microsoft.Agents.Hosting;
using MediatR;
using Serilog;
using YourApp.Orchestrator;
using YourApp.Orchestrator.Agents;
using YourApp.Orchestrator.Tools;
using YourApp.Orchestrator.Memory;
using YourApp.Orchestrator.Prompts;
using YourApp.Services;
using YourApp.Infrastructure;

// Configure Serilog
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

var config = builder.Configuration;

// ==========================================
// Azure Credential (MSI for all services)
// ==========================================
var credential = new DefaultAzureCredential();

// ==========================================
// Azure OpenAI Client (MSI)
// ==========================================
builder.Services.AddSingleton(sp =>
{
    var endpoint = new Uri(config["AzureOpenAI:Endpoint"]!);
    return new OpenAIClient(endpoint, credential);
});

// Adapter: OpenAIClient -> IChatClient for Agent Framework
builder.Services.AddSingleton<IChatClient>(sp =>
{
    var openAiClient = sp.GetRequiredService<OpenAIClient>();
    var chatModel = config["AzureOpenAI:ChatModel"]!;
    return new OpenAIChatClientAdapter(openAiClient, chatModel);
});

// ==========================================
// Cognitive Search (MSI)
// ==========================================
builder.Services.AddSingleton(sp =>
{
    var endpoint = new Uri(config["CognitiveSearch:Endpoint"]!);
    var indexName = config["CognitiveSearch:IndexName"]!;
    return new SearchClient(endpoint, indexName, credential);
});

// ==========================================
// Cosmos DB (MSI)
// ==========================================
builder.Services.AddSingleton(sp =>
{
    var endpoint = config["Cosmos:Endpoint"]!;
    return new CosmosClient(endpoint, credential);
});

// ==========================================
// Redis Connection
// ==========================================
builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var connString = config["Redis:ConnectionString"]!;
    return ConnectionMultiplexer.Connect(connString);
});

// ==========================================
// Memory Stores
// ==========================================
builder.Services.AddSingleton<IMemoryStore, RedisMemoryStore>();
builder.Services.AddSingleton<ICosmosStore, CosmosStore>();

// ==========================================
// Prompt Registry
// ==========================================
builder.Services.AddSingleton<PromptRegistry>();

// ==========================================
// HttpClient for Zendesk
// ==========================================
builder.Services.AddHttpClient("ZendeskClient");

// ==========================================
// Internal Services (not exposed as tools)
// ==========================================
builder.Services.AddScoped<AiModelService>();
builder.Services.AddScoped<ZendeskService>();
builder.Services.AddScoped<CognitiveSearchService>();

// ==========================================
// Tools (Controlled Exposure)
// ==========================================
builder.Services.AddSingleton<ToolConfig>();
builder.Services.AddScoped<ZendeskTool>();
builder.Services.AddScoped<SearchTool>();

// ==========================================
// Agents (Framework-based)
// ==========================================
builder.Services.AddScoped<SummarizationAgent>();
builder.Services.AddScoped<SentimentAgent>();
builder.Services.AddScoped<MacroSuggestionAgent>();
builder.Services.AddScoped<AutoEvaluationAgent>();

// ==========================================
// Agent Framework Hosting (Optional)
// Register agents with the framework host
// ==========================================
builder.Host.AddAIAgent("summary-agent", (sp, name) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var prompts = sp.GetRequiredService<PromptRegistry>();
    return new ChatClientAgent(
        chatClient, 
        instructions: prompts.Load("summary_v1"), 
        name: name
    );
});

builder.Host.AddAIAgent("sentiment-agent", (sp, name) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var prompts = sp.GetRequiredService<PromptRegistry>();
    return new ChatClientAgent(
        chatClient, 
        instructions: prompts.Load("sentiment_v1"), 
        name: name
    );
});

builder.Host.AddAIAgent("macro-agent", (sp, name) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var prompts = sp.GetRequiredService<PromptRegistry>();
    return new ChatClientAgent(
        chatClient, 
        instructions: prompts.Load("macro_v1"), 
        name: name
    );
});

builder.Host.AddAIAgent("evaluation-agent", (sp, name) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var prompts = sp.GetRequiredService<PromptRegistry>();
    return new ChatClientAgent(
        chatClient, 
        instructions: prompts.Load("evaluation_v1"), 
        name: name
    );
});

// ==========================================
// Orchestrator
// ==========================================
builder.Services.AddScoped<IAgentOrchestrator, AgentOrchestrator>();
builder.Services.AddScoped<TicketProcessor>();

// ==========================================
// MediatR Registration with Behaviors
// ==========================================
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    
    // Add pipeline behaviors (order matters - runs in order registered)
    cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
    cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
});

// ==========================================
// Controllers & API
// ==========================================
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ==========================================
// Build & Run
// ==========================================
var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

Log.Information("Application starting...");
app.Run();