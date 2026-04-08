using Microsoft.AspNetCore.ResponseCompression;
using StreamingSDK.Application;
using StreamingSDK.Application.Repository.Schema;
using StreamingSDK.Domain.IRepository;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;
using TrechtoStreamSDK.Components;
using TrechtoStreamSDK.Hubs;

var builder = WebApplication.CreateBuilder(args);

var supabaseUrl = builder.Configuration["Supabase:Url"];
var supabaseKey = builder.Configuration["Supabase:ApiKey"];
var options = new Supabase.SupabaseOptions
{
          AutoConnectRealtime = true
};

var supabase = new Supabase.Client(supabaseUrl, supabaseKey, options);
var meetingRepository = new MeetingRepository(supabase);
var userRepository = new UserRepository(supabase);
var clientRepository = new ThirdPartyRepository(supabase);

builder.Services.AddSingleton<MeetingRoomService>();
builder.Services.AddSingleton<MeetingViewModel>();

builder.Services.AddSingleton<IMeetingsRepository>(meetingRepository);
builder.Services.AddSingleton<IUserRepository>(userRepository);
builder.Services.AddSingleton<IThirdPartyRepository>(clientRepository);

builder.Services.AddSingleton<IHubConnectionService, HubConnectionService>();


builder.Services.AddSingleton<RecordingSessionService>();
builder.Services.AddSingleton<RecordingSingleton>();
builder.Services.AddHostedService<RecordingBackgroundService>();
// Add services to the container.
builder.Services.AddRazorComponents()
          .AddInteractiveWebAssemblyComponents()

    .AddInteractiveServerComponents();

builder.Services.AddSignalR(e =>
{
    /*      e.ClientTimeoutInterval = TimeSpan.FromSeconds(10);
          e.KeepAliveInterval = TimeSpan.FromSeconds(5);*/
          e.ClientTimeoutInterval = TimeSpan.FromSeconds(60); // default ~30
          e.KeepAliveInterval = TimeSpan.FromSeconds(15);
          e.EnableDetailedErrors = true;
          // e.MaximumReceiveMessageSize = 102400000;
})
.AddMessagePackProtocol();

builder.Services.AddCors(options =>
{
          options.AddDefaultPolicy(policy => policy.AllowAnyHeader().SetIsOriginAllowed(x => _ = true).AllowAnyHeader().AllowAnyOrigin().WithExposedHeaders("X-Pagination").WithExposedHeaders("Access-Token"));
});
builder.Services.AddResponseCompression(opts =>
{
          opts.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
              ["application/octet-stream"]);
});

/*builder.WebHost.UseSentry(o =>
{
          o.Dsn = "https://a6f9c1953b8a4fa36cd31d7e8806c381@o4508250249887744.ingest.us.sentry.io/4508797780688896";
          // When configuring for the first time, to see what the SDK is doing:
          o.Debug = true;
});*/

builder.Services.AddMemoryCache();
var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();


app.UseWebSockets();
app.Use(async (context, next) =>
{
          /*
          context.Response.Headers.Add("Cross-Origin-Opener-Policy", "same-origin");
          context.Response.Headers.Add("Cross-Origin-Embedder-Policy", "require-corp");
*/
          //  AppLog.Log($"Websocket request : {context.WebSockets.IsWebSocketRequest} {context.Request.Path} {JsonSerializer.Serialize(context.WebSockets.WebSocketRequestedProtocols)}");
          if (context.Request.Path == "/ws")
          {
                    if (context.WebSockets.IsWebSocketRequest)
                    {
                              var webSocket = await context.WebSockets.AcceptWebSocketAsync();
                              var handler = context.RequestServices.GetRequiredService<RecordingSessionService>();
                              await handler.HandleAsync(context, webSocket);
                    }
                    else
                    {
                              //    AppLog.Log($"Websocket request : {context.WebSockets.IsWebSocketRequest} {context.Request.Path}");

                              /*  var webSocket = await context.WebSockets.AcceptWebSocketAsync();
                                var handler = context.RequestServices.GetRequiredService<RecordingSessionService>();
                                await handler.HandleAsync(context, webSocket);*/
                              context.Response.StatusCode = 400;
                    }
          }
          else
          {
                    try
                    {
                              await next();
                    }
                    catch { }
          }
});

app.UseAntiforgery();
//app.MapFallbackToFile("index.html");
app.UseStaticFiles();
app.MapStaticAssets();
app.MapRazorComponents<App>()
         .AddInteractiveWebAssemblyRenderMode()
    .AddInteractiveServerRenderMode()
               .AddAdditionalAssemblies(typeof(TrechtoStreamSDK.Client.Pages.MeetingSession).Assembly);

app.MapHub<MeetingHub>(HubRoutes.MeetingManager);

app.Run();
