using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Client.Services.Models
{
          public class MediaStreamMerger : IAsyncDisposable
          {
                 
                    private IJSRuntime JS { get; set; }

                    private IJSObjectReference? MergerModule;

                    private IJSObjectReference? Merger;

                    public MediaStreamMerger(IJSRuntime jS)
                    {
                              JS = jS;

                    }

                    public async Task SetOutputSizeAsync(int width,int height) 
                    {
                              Console.WriteLine(Merger is null);
                              await MergerModule!.InvokeAsync<IJSObjectReference>("videoMergerInterop.setOutputSize", Merger,width, height);

		}

                    public async Task InitializeAsync(int width,int height) 
                    {
                              MergerModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/VideoStreamMerger.js");

                              Merger = await MergerModule.InvokeAsync<IJSObjectReference>("videoMergerInterop.createWithSize", width,height);
                              Console.WriteLine($"{Merger is null} {Merger}");
                              
                    }

                    public async Task InitializeAsync(object options = null!)
                    {

                              MergerModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/VideoStreamMerger.js");
                              
                              Merger =options==null?  await MergerModule.InvokeAsync<IJSObjectReference>("videoMergerInterop.create"): await MergerModule.InvokeAsync<IJSObjectReference>("videoMergerInterop.createWithOptions", options);
                    
                    }

                    public async Task<Tuple<int,int>> GetSize() 
                    {
                              if(MergerModule is  null) 
                              {
                                        return new Tuple<int, int>(0, 0);
                              }
                              var width = await MergerModule.InvokeAsync<int>("videoMergerInterop.getWidth",Merger);
                              var height = await MergerModule.InvokeAsync<int>("videoMergerInterop.getHeight",Merger);
                              return new Tuple<int, int>(width, height);
                    }

                    public async Task AddStreamAsync(IJSObjectReference mediaStream)
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        /*var videoTrack = mediaStream.GetFirstVideoTrack();
                                        var settings= videoTrack.GetSettings();*/
                                      //  await MergerModule.InvokeVoidAsync("videoMergerInterop.addStreamWithSettings", Merger, mediaStream.JSRef, new {width=settings.Width,height=settings.Height});
                                       Merger= await MergerModule.InvokeAsync<IJSObjectReference>("videoMergerInterop.addStream", Merger, mediaStream);
                              }
                    }

                    public async Task AddStreamAsync(IJSObjectReference mediaStream, object settings)
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        await MergerModule.InvokeVoidAsync("videoMergerInterop.addStreamWithsettings", Merger, mediaStream, settings);
                              }
                    }

                    public async Task RemoveStreamAsync(IJSObjectReference mediaStream)
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        try
                                        {
                                                  await MergerModule.InvokeVoidAsync("videoMergerInterop.removeStream", Merger, mediaStream);
                                        }
                                        catch { }
                              }
                    }
                    

                    public async Task StartAsync()
                    {
                              
                              if (Merger != null && MergerModule != null)
                              {
                                        await MergerModule.InvokeVoidAsync("videoMergerInterop.start", Merger);
                              }
                    }

                    public async Task StopAsync()
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        await MergerModule.InvokeVoidAsync("videoMergerInterop.stop", Merger);
                              }
                    }

                    public async Task<IJSObjectReference?> GetResultAsync()
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        return  await MergerModule.InvokeAsync<IJSInProcessObjectReference>("videoMergerInterop.getResult", Merger);
                              }
                              return null;
                    }

                    public async Task<T> GetPropertyAsync<T>(string prop)
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        return await MergerModule.InvokeAsync<T>("videoMergerInterop.getProperty", Merger, prop);
                              }
                              throw new InvalidOperationException("Merger not initialized.");
                    }

                    public async Task SetPropertyAsync<T>(string prop, T value)
                    {
                              if (Merger != null && MergerModule != null)
                              {
                                        await MergerModule.InvokeVoidAsync("videoMergerInterop.setProperty", Merger, prop, value);
                              }
                    }

                    public async ValueTask DisposeAsync()
                    {
                              if (Merger is not null)
                              {
                                        await Merger.DisposeAsync();
                              }
                              if (MergerModule is not null)
                              {
                                        await MergerModule.DisposeAsync();
                              }
                    }
          }
}
