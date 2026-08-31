using LSCore.Auth.Key.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using Sample.ApiClient.Backend.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.AddLSCoreAuthKey<SampleKeyProvider>();
var app = builder.Build();
app.UseLSCoreExceptionsHandler();
app.UseLSCoreAuthKey();
app.MapControllers();
app.Run();

// Exists so the integration tests can reference this app's entry point.
public partial class Program { }
