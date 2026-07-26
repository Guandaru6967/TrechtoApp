using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using StreamingSDK.Application;
using StreamingSDK.Application.Repository.Implementation;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using StreamingSDK.Domain.IService;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Client.Services;

namespace TrechtoStreamSDK.Hubs
{
          public partial class MeetingHub : Hub
          {
                    protected IUserRepository UserRepository { get; set; }
                    /// <summary>
                    /// ConnectionId->UserId
                    /// </summary>

                    protected Dictionary<string, string> WebRTCOfferDictionary { get; } = new Dictionary<string, string>();
                    protected IMeetingsRepository MeetingsRepository { get; set; }
                    protected IHubConnectionService ConnectionService { get; set; }
                    protected RecordingSingleton RecordSingleton { get; set; }
                    protected IConfiguration Configuration;
                    protected IMemoryCache MemoryCache;
                    ILogger<MeetingHub> logger;
                    public MeetingHub(ILogger<MeetingHub> _logger,IConfiguration config,IMemoryCache cache, IUserRepository userRepository, IMeetingsRepository meetingsRepository, IHubConnectionService connectionService, RecordingSingleton recordSingleton)
                    {
                              Configuration = config;
                              UserRepository = userRepository;
                              MeetingsRepository = meetingsRepository;
                              //AppLog.Log("Meeting Hub initialized");
                              MemoryCache = cache;
                              ConnectionService = connectionService;
                              RecordSingleton = recordSingleton;
                              logger = _logger;
                    }

                    public async override Task OnConnectedAsync()
                    {
                              await base.OnConnectedAsync();
                              AppLog.Log($"{Context.UserIdentifier} has connected  ");


                    }


                    public async Task CompleteRecording(RecordingCompleteRequest request)
                    {

                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x => x.RecordingId == request.RecordingId);
                              if (session is not null)
                              {
                                        session.IsOnComplete = true;
                              }
                    }

                    protected void MeetingRecordSessionComplete(string meetingid) 
                    {
                              AppLog.Log($"Recording session for meeting {meetingid} is complete.");
                              if (RecordSingleton.RecordingSession.Where(x => x.MeetingId == meetingid).Any())
                              {
                                        var recordSession = RecordSingleton.RecordingSession.Where(x => x.MeetingId == meetingid).FirstOrDefault();
                                        if (recordSession is not null)
                                        {
                                                  AppLog.Log($"Setting recording session by user {recordSession.UserId} of meeting id {recordSession.MeetingId} to COMPLETE.");
                                                  recordSession.IsOnComplete = true;
                                        }
                              }
                    }
                    protected void RecordSessionComplete(string userid)
                    {
                              AppLog.Log($"{userid} : Recordings meeting ids: {JsonSerializer.Serialize(RecordSingleton.RecordingSession.Select(x=>x.MeetingId).ToList()) } userids \n {JsonSerializer.Serialize(RecordSingleton.RecordingSession.Select(x => x.UserId).ToList())}");
                              if (RecordSingleton.RecordingSession.Where(x => x.UserId == userid).Any())
                              {
                                        var recordSession = RecordSingleton.RecordingSession.Where(x => x.UserId == userid).FirstOrDefault();
                                        if (recordSession is not null)
                                        {
                                                  AppLog.Log($"Setting recording session by user {recordSession.UserId} of meeting id {recordSession.MeetingId} to COMPLETE.");
                                                  recordSession.IsOnComplete = true;
                                        }
                              }
                    }

                    


          }

}
