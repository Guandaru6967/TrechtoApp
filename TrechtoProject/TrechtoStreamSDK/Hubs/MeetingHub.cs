using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.IRepository;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamingSDK.Services.VideoStorage;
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
                    protected IChatAttachmentStorageService ChatAttachmentStorage { get; }
                    protected ChatAttachmentTicketService ChatAttachmentTickets { get; }
                    protected IVideoStorageProviderFactory VideoStorageProviders { get; }
                    ILogger<MeetingHub> logger;
                    public MeetingHub(ILogger<MeetingHub> _logger,IConfiguration config,IMemoryCache cache, IUserRepository userRepository, IMeetingsRepository meetingsRepository, IHubConnectionService connectionService, RecordingSingleton recordSingleton, IChatAttachmentStorageService chatAttachmentStorage, ChatAttachmentTicketService chatAttachmentTickets, IVideoStorageProviderFactory videoStorageProviders)
                    {
                              Configuration = config;
                              UserRepository = userRepository;
                              MeetingsRepository = meetingsRepository;
                              //AppLog.Log("Meeting Hub initialized");
                              MemoryCache = cache;
                              ConnectionService = connectionService;
                              RecordSingleton = recordSingleton;
                              ChatAttachmentStorage = chatAttachmentStorage;
                              ChatAttachmentTickets = chatAttachmentTickets;
                              VideoStorageProviders = videoStorageProviders;
                              logger = _logger;
                    }

                    public async override Task OnConnectedAsync()
                    {
                              await base.OnConnectedAsync();
                              AppLog.Log($"{Context.UserIdentifier} has connected  ");


                    }


                    public async Task CompleteRecording(RecordingCompleteRequest request)
                    {
                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x =>
                                        x.RecordingId == request.RecordingId && !x.ExplicitlyCompleted && !x.FinalizationUploadStarted);
                              if (session is not null)
                                        await RecordSingleton.MarkRecordingCompleteAsync(session);
                    }

    /*                protected void MeetingRecordSessionComplete(string meetingid) 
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
                    }*/


                    


          }

}
