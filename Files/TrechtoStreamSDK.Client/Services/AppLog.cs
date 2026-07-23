using System.Runtime.CompilerServices;
using System.Text.Json;

namespace TrechtoStreamSDK.Client.Services
{
          public enum AppState 
          {
                    DEBUG=0x0,
                    RELEASE=0x1, 

          }
          public partial class AppLog
          {
/*#if DEBUG

                    static AppState state { get; set; } =AppState.DEBUG;
#elif RELEASE

                    static AppState state { get; set; } =AppState.RELEASE;
#endif*/

                    static AppState state { get; set; } = AppState.DEBUG;
                    void Log(object message,
    [CallerMemberName] string member = "",
    [CallerFilePath] string file = "",
    [CallerLineNumber] int line = 0)
                    {
                              if (state == AppState.DEBUG)
                              {
                                        int? logNum = message as int?;
                                        if (logNum is not null)
                                        {
                                                 message=logNum;
                                                  
                                        }
                                        string? logString = message as string;
                                        if (logString == null)
                                        {
                                                  Console.WriteLine(JsonSerializer.Serialize(message));
                                                  
                                        }
                                        Console.WriteLine(logString);
                              }
                              Console.WriteLine($"{message} (from {member} in {file} at line {line}) \n");
                    }
                    public static void Log(object log)
                    {
                              if (state == AppState.DEBUG)
                              {
                                        int? logNum = log as int?;
                                        if (logNum is not null)
                                        {
                                                  Console.WriteLine(logNum);
                                                  System.Diagnostics.Trace.WriteLine(logNum);
                                                  return;
                                        }
                                        string? logString = log as string;
                                        if (logString == null)
                                        {
                                                  try
                                                  {
                                                            Console.WriteLine($"[{GetTime()}] {JsonSerializer.Serialize(log)}\n");
                                                  }
                                                  catch { }
/*#if !DEBUG
                                                  try
                                                  {
                                                            System.Diagnostics.Trace.WriteLine($"[{GetTime()}] {log} \n");
                                                  }
                                                  catch { }
#endif*/
          }
                                        try
                                        {
                                                  Console.WriteLine($"[{GetTime()}] {logString}\n");
                                        }
                                        catch { }
/*#if !DEBUG
                                        try
                                        {
                                                  System.Diagnostics.Trace.WriteLine($"[{GetTime()}]  {logString}\n");
                                        }
                                        catch { }
#endif*/
                              }
                    }
                    public static string GetTime() 
                    {
                              var utcNow = DateTime.UtcNow;

                              // Find East Africa Standard Time zone
                         //     var eatZone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Nairobi");

                              // Convert UTC to EAT
                              //var eatTime = TimeZoneInfo.ConvertTimeFromUtc(utcNow, eatZone);
                              return utcNow.ToString("g");
                    }
                    public static void Log(string description,object log)
                    {
                              try
                              {
                                        if (state == AppState.DEBUG)
                                        {
                                                  int? logNum = log as int?;
                                                  if (logNum is not null)
                                                  {
                                                            try
                                                            {
                                                                      Console.WriteLine($"[{GetTime()}] {description} :  {logNum}\n");
                                                            }
                                                            catch { }
/*#if !DEBUG
                                                            System.Diagnostics.Trace.WriteLine($"{description} :  {logNum}\n");
#endif*/
                                                            return;
                                                  }
                                                  string? logString = log as string;
                                                  if (logString == null)
                                                  {
                                                            Console.WriteLine($"{description} : {JsonSerializer.Serialize(log)}\n");
/*#if !DEBUG
                                                            System.Diagnostics.Trace.WriteLine($"{description} : {JsonSerializer.Serialize(log)}\n");
#endif*/
                                                  }
                                                  Console.WriteLine($"[{GetTime()}] {description} : {logString}\n");
/*#if !DEBUG
                                                  System.Diagnostics.Trace.WriteLine($"[{GetTime()}] {description} : {logString}\n");
#endif*/
                                        }
                              }
                              catch { }
                    }
                    public static void Log() 
                    {
                              Console.WriteLine();
                             //    System.Diagnostics.Trace.WriteLine();
                    }
          }
}
