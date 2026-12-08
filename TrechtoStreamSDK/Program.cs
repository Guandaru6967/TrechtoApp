using Microsoft.AspNetCore.ResponseCompression;
using Scalar.AspNetCore;
using StreamingSDK.Application;
using StreamingSDK.Application.Repository.Schema;
using StreamingSDK.Application.Service;
using StreamingSDK.Domain.IRepository;
using StreamingSDK.Domain.IService;
using System.Text;
using TrechtoStreamingSDK.Services;
using TrechtoStreamingSDK.Services.VideoStorage;
using TrechtoStreamingSDK.Services.VideoStorage.Providers;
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
builder.Services.AddSingleton<IMeetingService, MeetingService>();
builder.Services.AddSingleton<IMeetingsRepository>(meetingRepository);
builder.Services.AddSingleton<IUserRepository>(userRepository);
builder.Services.AddSingleton<IThirdPartyRepository>(clientRepository);

builder.Services.AddSingleton<IHubConnectionService, HubConnectionService>();
builder.Services.AddSingleton<IChatAttachmentStorageService, ChatAttachmentStorageService>();
builder.Services.AddSingleton<ChatAttachmentTicketService>();
//builder.Services.AddSingleton<TrechtoStreamSDK.Client.Services.RecordingService>();

builder.Services.AddHttpClient("MuxVideoStorage", client => client.Timeout = TimeSpan.FromMinutes(5));
builder.Services.AddHttpClient("BunnyStream", client => client.Timeout = TimeSpan.FromMinutes(15));
builder.Services.AddSingleton<MuxVideoStorageProvider>();
builder.Services.AddSingleton<BunnyStreamVideoStorageProvider>();
builder.Services.AddSingleton<IVideoStorageProviderFactory, VideoStorageProviderFactory>();

builder.Services.AddSingleton<RecordingSessionService>();
builder.Services.AddSingleton<RecordingSingleton>();

builder.Services.AddHostedService<RecordingBackgroundService>();
// Add services to the container.
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents().AddInteractiveServerComponents();
builder.Services.AddLogging();
builder.Services.AddSignalR(e =>
{
    /*      e.ClientTimeoutInterval = TimeSpan.FromSeconds(10);/
          e.KeepAliveInterval = TimeSpan.FromSeconds(5);*/
          e.ClientTimeoutInterval = TimeSpan.FromSeconds(35); // default ~30
          e.KeepAliveInterval = TimeSpan.FromSeconds(15);
          e.EnableDetailedErrors = true;
          e.MaximumReceiveMessageSize = null;// 1024*1024*4;
}).AddMessagePackProtocol();

//INT
/*builder.Services.AddCors(options =>
{
          options.AddDefaultPolicy(policy => policy.AllowAnyHeader().SetIsOriginAllowed(x => _ = true).AllowAnyHeader().AllowAnyOrigin().WithExposedHeaders("X-Pagination").WithExposedHeaders("Access-Token"));
});*/
//SER

builder.Services.AddCors(options =>
{
          options.AddPolicy("CorsPolicy", policy =>
          {
                    policy
                        .WithOrigins(
                            "https://trechto.in",
                            "https://meet.trechto.in")
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .AllowCredentials()
                        .WithExposedHeaders("Access-Token", "X-Pagination");
          });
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
builder.Services.AddControllers().AddJsonOptions(options =>
{
          options.JsonSerializerOptions.PropertyNamingPolicy = null;
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddEndpointsApiExplorer();

//var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
builder.Services.AddSwaggerGen();
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var key = Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]);
/*builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
              options.RequireHttpsMetadata = false;
              options.SaveToken = true;
              options.TokenValidationParameters = new TokenValidationParameters
              {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwtSettings["Issuer"],
                        ValidAudience = jwtSettings["Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(key)
              };
              // Enable SignalR authentication with access tokens
              options.Events = new JwtBearerEvents
              {
                        OnMessageReceived = context =>
                        {
                                  var accessToken = context.Request.Query["access_token"];
                                  var path = context.HttpContext.Request.Path;
                                  //var token = context.Request.Cookies["access_token"];
                                  // Check if the request is for SignalR
                                  if (!string.IsNullOrEmpty(accessToken) &&
                                  (path.StartsWithSegments($"/{HubRoutes.MeetingManager.TrimStart('/')}")
                                        || path.StartsWithSegments($"/{HubRoutes.MeetingChat.TrimStart('/')}")))
                                  {
                                            context.Token = accessToken;
                                            //context.HttpContext.User.
                                  }
                                  return Task.CompletedTask;
                        }
              };
    });*/
var app = builder.Build();
// Configure the HTTP request pipeline.

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
//
app.MapControllers();
app.UseWebAssemblyDebugging();
app.MapSwagger("/openapi/{documentName}.json");
app.MapScalarApiReference("documentation", options => options
    .WithTitle("Trechto StreamSDK API Documentation")
    .WithOpenApiRoutePattern("/openapi/{documentName}.json"));

//SER
#if RELEASE
app.UseForwardedHeaders();
#endif

//INT
#if RELEASE
//app.UseHttpsRedirection();
#endif

app.UseWebSockets();
/*app.Use(async (context, next) =>
{

          context.Response.Headers.Add("Cross-Origin-Opener-Policy", "same-origin");
          context.Response.Headers.Add("Cross-Origin-Embedder-Policy", "require-corp");
 
          
          //  AppLog.Log($"Websocket request : {context.WebSockets.IsWebSocketRequest} {context.Request.Path} {JsonSerializer.Serialize(context.WebSockets.WebSocketRequestedProtocols)}");
          
      *//*    if (context.Request.Path == "/ws")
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

                              *//*  var webSocket = await context.WebSockets.AcceptWebSocketAsync();
                                var handler = context.RequestServices.GetRequiredService<RecordingSessionService>();
                                await handler.HandleAsync(context, webSocket);*//*
                              context.Response.StatusCode = 400;
                    }
          }
          else
          {
                   await next();
                  *//*  }
                    catch { }
          }
});*/


//INT
//app.UseCors(options => options.AllowAnyHeader().SetIsOriginAllowed(x => _ = true).AllowAnyHeader().AllowAnyOrigin().WithExposedHeaders("Access-Token").WithExposedHeaders("X-Pagination"));
//SER
app.UseRouting();
app.UseCors("CorsPolicy");

app.UseAntiforgery();
app.UseStaticFiles();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveWebAssemblyRenderMode().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(TrechtoStreamSDK.Client.Pages.MeetingSessionComponent).Assembly);
app.MapHub<MeetingHub>(HubRoutes.MeetingManager);

app.Run();
