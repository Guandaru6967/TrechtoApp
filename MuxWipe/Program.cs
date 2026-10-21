using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

var tokenId = "80a569f9-bd80-4bc5-840a-353a94afd300";
var tokenSecret = "bIXZuIoUYwGkFYtyJb25lHJhKXsCF6Lupn09IJVskNLNX8S4HR4moRDwb27sGM3vhG9wHOjYjUV";

using var client = new HttpClient();

var auth = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{tokenId}:{tokenSecret}"));

client.DefaultRequestHeaders.Authorization =new AuthenticationHeaderValue("Basic", auth);
client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

// Fetch all assets



while (true)
{
          Console.Write("Delete all mux assets ? [y/n] ");
         // var text = Console.ReadLine();
          if (true)//text == "y")
          {
                    HttpResponseMessage response = null;
                    try
                    {
                              response = await client.GetAsync("https://api.mux.com/video/v1/assets?limit=200");
                    }
                    catch(Exception e) 
                    {
                              Console.WriteLine($"Error fetching assets :  {e.Message} \n Attempting to fetch assets again.");
                              continue;  
                    }
                    
                    try
                    {
                              response!.EnsureSuccessStatusCode();
                    }
                    catch (Exception e)
                    {
                              if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests) 
                              {

                              }
                              continue;
                    }
                    var json = await response.Content.ReadAsStringAsync();

                    using var doc = System.Text.Json.JsonDocument.Parse(json);

                    var assets = doc.RootElement.GetProperty("data");

                    Console.WriteLine($"Found {assets.GetArrayLength()} assets.");

                    var options = new ParallelOptions
                    {
                              MaxDegreeOfParallelism = 20
                    };
                    await Parallel.ForEachAsync(assets.EnumerateArray(), options, async (asset, cancellationToken) =>
                    {
                              var assetId = asset.GetProperty("id").GetString();

                              Console.WriteLine($"Deleting {assetId}...");

                              var deleteResponse = await client.DeleteAsync($"https://api.mux.com/video/v1/assets/{assetId}");

                              try
                              {
                                        deleteResponse.EnsureSuccessStatusCode();
                              }
                              catch (Exception e)
                              {
                                        Console.WriteLine("Failed to download file : ",e.Message);
                              }
                    });
                    Thread.Sleep(6000);
          }
        

          Console.WriteLine("All assets deleted.");
}