
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using TrechtoStreamSDK.Client.Components;
using TrechtoStreamSDK.Client.Pages;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
/*builder.UseSentry(o =>
{
          o.Dsn = "https://a0eec8c09f87d1c76312923c94124c9c@o4508250249887744.ingest.us.sentry.io/4510957710147584";
          // When configuring for the first time, to see what the SDK is doing:
          o.Debug = true;
});*/
builder.Services.AddSingleton<MeetingRoomService>();
builder.Services.AddSingleton<MeetingRecordingSessionService>();
builder.Services.AddSingleton<MeetingViewModel>();
//builder.Services.AddSingleton<IMeetingSession, MeetingSession>();
//var authService = new AuthService();
//builder.Services.AddSingleton<IAuthService, AuthService>();
//builder.Services.AddSingleton<MeetingService, MeetingSessionService>();
builder.RootComponents.RegisterCustomElement<MeetingSessionComponent>("meeting-component");
//builder.RootComponents.RegisterCustomElement<MeetingComponent>("meeting-component");
builder.Services.AddLocalStorageServices();
var host = builder.Build();//.BlazorJSRunAsync();
await host.RunAsync();
