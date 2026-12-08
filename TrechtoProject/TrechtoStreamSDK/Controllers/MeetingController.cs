
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json.Linq;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using StreamingSDK.Domain.IService;
using Supabase.Gotrue;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamingSDK.Services.VideoStorage;
using TrechtoStreamSDK.Client.Services;
namespace TrechtoStreamingSDK.Controllers
{
          /// <summary>
          /// API controller that manages meetings, participants, and recording lifecycle.
          /// All endpoints are routed under "api/meetings".
          /// </summary>
          [ApiController]
          [IgnoreAntiforgeryToken]
          [Route("api/meetings/")]
          [AllowAnonymous]
          public class MeetingController:ControllerBase
          {
                    protected IMeetingsRepository MeetingsRepository { get; set; }
                    IUserRepository UserRepository { get; set; }
                    IConfiguration Configuration { get; set; }
                    IMeetingService MeetService { get; set; }
                    RecordingSingleton RecordSessionService { get; set; }
                    private readonly IVideoStorageProviderFactory _videoStorageProviders;
                    private readonly IHttpClientFactory _httpClientFactory;
                    /// <summary>
                    /// Constructs a new <see cref="MeetingController"/>.
                    /// </summary>
                    /// <param name="meetingService">Service responsible for meeting domain operations.</param>
                    /// <param name="meetingsRepository">Repository for meeting persistence.</param>
                    /// <param name="userRepository">Repository for user persistence.</param>
                    /// <param name="configuration">Application configuration.</param>
                    /// <param name="recordSession">Singleton recording session manager.</param>
                    readonly IMemoryCache MemoryCache;
                    public MeetingController(IMemoryCache cache,IMeetingService meetingService,IMeetingsRepository meetingsRepository,IUserRepository userRepository,IConfiguration configuration, RecordingSingleton recordSession, IVideoStorageProviderFactory videoStorageProviders, IHttpClientFactory httpClientFactory) 
                    {
                              MeetingsRepository = meetingsRepository;
                              Configuration=configuration;
                              UserRepository = userRepository;
                              MeetService = meetingService;
                              RecordSessionService=recordSession;
                              _videoStorageProviders = videoStorageProviders;
                              _httpClientFactory = httpClientFactory;
                              MemoryCache=cache;
                    }
                    /// <summary>
                    /// Creates a meeting 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("meeting-create")]
                   // [Authorize(Roles ="Client,User")]
                    public async Task<ActionResult> CreateMeeting(MeetingCreateRequest request) 
                    {
                              Console.WriteLine("Meeting create called .....");
                              var meetingEntity = new MeetingEntity
                              {
                                        Id = Guid.NewGuid().ToString(),
                                        Title = request.Title,
                                        Description = request.Description,
                                        StartTime = request.StartTime,
                                        EndTime = request.EndTime,
                                        HostId = request.HostId,
                                        PassCode = request.MeetingPassCode,
                                        Duration = request.Duration,
                                        TimeStamp = DateTime.UtcNow,
                                        IsHostFirstProtocol=request.IsHostFirstProtocol
                              };
                              var response = new StreamSDKResponse { };
                              if (request is null)
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }

                              var meetingSettings=new MeetingSettings
                              { 
                                        AudioEnabled=request.MeetingSettings.AudioEnabled,
                                        MeetingChatMode=request.MeetingSettings.MeetingChatMode,
                                        Id=Guid.NewGuid().ToString(),
                                        MeetingId=meetingEntity.Id,
                                        HandRaisingEnabled=request.MeetingSettings.HandRaisingEnabled,
                                        JoiningCriteria=request.MeetingSettings.JoiningCriteria,
                                        RecordEnabled=request.MeetingSettings.RecordEnabled,
                                        ScreenEnabled=request.MeetingSettings.ScreenEnabled,
                                        VideoEnabled=request.MeetingSettings.VideoEnabled
                              };

                              var meetingProfile = await MeetService.CreateMeeting(meetingEntity, meetingSettings, request.HostId);

                              var createHost = async() =>
                              {
                                        // A display name must not be derived from the first few characters
                                        // of a caller-controlled user ID; different members can share that prefix.
                                        var username = string.IsNullOrWhiteSpace(request.HostUserName)
                                                  ? await GenerateUniqueAnonymousUserNameAsync()
                                                  : request.HostUserName;
                                       var  user = new UserEntity 
                                       {
                                                 Id = request.HostId == string.Empty ? Guid.NewGuid().ToString() : request.HostId, 
                                                 UserName = username, 
                                                 Email = string.Empty,
                                                 IsVerified = false,
                                                 TimeStamp = DateTime.UtcNow, 
                                                 Role = "user",//a permanent app user if anonymous only temporary user
                                                 
                                       };
                                        await UserRepository.AddUser(user);
                                        var meeting = await MeetingsRepository.GetMeeting(meetingProfile.Meeting.Id);
                                        meeting.HostId = user.Id;
                                        await MeetingsRepository.UpdateMeeting(meeting);
                              };

                              if (request.HostId != string.Empty)
                              {
                                        var user = await UserRepository.GetUserbyId(request.HostId);
                                        
                                        if (user is null)
                                        {
                                                  await createHost();
                                        }
                              }
                              else 
                              {
                                        await createHost();
                              }

                             // var meetingResponse = new { Meeting = meeting, ChatRoom = string.Empty, ChatMessages =string.Empty, Participants =0, MeetingSettings =4};

                              response.Data = meetingProfile;
                              response.Status = true;
                              response.Message = "successfully created meeting ";
                              return Ok(response);
                    }
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("register-meeting-host")]
                    public async Task<ActionResult> CreateMeetingHost(MeetingHostRegistrationRequest request)
                    {
                              var response = new StreamSDKResponse { Data=null,Message=$"Could not find specified meeting of id {request.MeetingId}"};
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              if(meeting is null) 
                              {
                                        return Ok(response);
                              }
                              response.Status = true;
                              response.Message = "successfully registered as user";
                              meeting.HostId = request.UserId;
                              await MeetingsRepository.UpdateMeeting(meeting);
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              if (user is null || user == null)
                              {
                                        /*response.Message = "Invalid username,email or password";
                                        response.Status = false;
                                        response.Data = null;
                                        return Ok(response);*/
                                        user = await UserRepository.GetUserbyId(request.UserId);
                                        if (user is null || user == null)
                                        {
                                                  user = await UserRepository.GetUserbyUserName(request.UserId);
                                                  if (user is null || user == null)
                                                  {
                                                            user = new UserEntity { Id = Guid.NewGuid().ToString(), UserName = await GenerateUniqueAnonymousUserNameAsync(), Email = string.Empty, IsVerified = false, TimeStamp = DateTime.UtcNow, Role = "anonymous-user" };
                                                            await UserRepository.AddUser(user);
                                                            response.Data = user;
                                                  }
                                        }

                              }
                              return Ok(response);
                    }
                    /// <summary>
                    /// Gets a meeting recording using the meeting id
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns name="response"></returns>
                    [HttpPost("meeting-recording")]
                    [IgnoreAntiforgeryToken]
                    public async Task<ActionResult> GetMeetingRecording(MeetingRecordingRequest request) 
                    {
                              var response = new StreamSDKResponse { Message="invalid recording id "};

                              if (request is null)
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }
                              IMeetingRecording recording = null ;
                              if (request.RecordingId!=string.Empty)
                              {
                                        recording = await MeetingsRepository.GetMeetingRecording(request.RecordingId);
                                        if(recording is null) 
                                        {
                                                  response.Message = $"no meeting recording of id {request.RecordingId}";
                                                  return Ok(response);
                                        }
                                      //  recording=await ConfirmRecordingAsset(recording);
                                        if (BCrypt.Net.BCrypt.Verify(request.PassCode, recording.PassCode)) 
                                        {
                                                  response.Data = new MeetingRecordingResponse{
                                                            MeetingRecording = new MeetingRecordingEntity
                                                            {
                                                                      Id = recording.Id,
                                                                      AudioUrl = recording.AudioUrl,
                                                                      Duration = recording.Duration,
                                                                      EndTime = recording.EndTime,
                                                                      MeetingId = recording.MeetingId,
                                                                      PassCode = recording.PassCode,
                                                                      RecordingParticipantId = recording.RecordingParticipantId,
                                                                      StartTime = recording.StartTime,
                                                                      Title = recording.Title,
                                                                      VideoUrl = recording.VideoUrl,
                                                                      AssetId = recording.AssetId,
                                                                       PlaybackId = recording.PlaybackId,
                                                                       UploadId=recording.UploadId
                                                            },
                                                           
                                                  };
                                        }
                                        else 
                                        {
                                                  response.Message = "invalid meeting recording password";
                                                  return Ok(response);
                                        }

                              }
                            
                              return Ok(response);
                    }

                    /*[HttpGet("meeting-join")]
                    public async Task<ActionResult> View(MeetingJoinRequest request) 
                    {
                              var response = new object();
                              //return;
                              return Ok(response);
                    }*/
                    /// <summary>
                    /// gets all recordings of a meeting
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("meeting-recordings")]
                    public async Task<ActionResult> GetMeetingRecordings(MeetingRecordingsRequest request)
                    {
                              var response = new StreamSDKResponse { Message = "invalid meetingid or password" };
                              if (request is null)
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }
                              IMeetingRecording recording = null;
                              if (request.MeetingId != string.Empty)
                              {
                                        var recordings = await MeetingsRepository.GetMeetingRecordingByMeetingId(request.MeetingId);
                                        AppLog.Log(JsonSerializer.Serialize(recordings));
                                        var listing = new List<MeetingRecordingResponse> { };
                                        response.Message = "success";
                                        var ordered = recordings.OrderBy(x => x.StartTime).Where(x => x.State == RecordingStatus.COMPLETE|| x.State==RecordingStatus.READY).ToList();
                                        foreach(var recordingapp in ordered)
                                        {
                                                  recording = await ConfirmRecordingAsset(recordingapp);
                                                  if (recording is null || recording.State != RecordingStatus.READY)
                                                  {
                                                            // Only list a Bunny recording after at least one playable rendition is ready.
                                                            if (_videoStorageProviders.GetForRecording(recordingapp.VideoUrl).Name.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase))
                                                                      continue;
                                                  }
                                                  JsonSerializer.Serialize("Affirmed meeting created...");
                                                  var meetingRecording = new MeetingRecordingResponse
                                                  {
                                                            MeetingRecording = new MeetingRecordingEntity
                                                            {
                                                                      Id = recording.Id,
                                                                      AudioUrl = recording.AudioUrl,
                                                                      Duration = recording.Duration,
                                                                      EndTime = recording.EndTime,
                                                                      MeetingId = recording.MeetingId,
                                                                      PassCode = recording.PassCode,
                                                                      RecordingParticipantId = recording.RecordingParticipantId,
                                                                      StartTime = recording.StartTime,
                                                                      Title = recording.Title,
                                                                      VideoUrl = recording.VideoUrl,
                                                                      AssetId = recording.AssetId,
                                                                      PlaybackId=recording.PlaybackId,
                                                                      UploadId=recording.UploadId,
                                                                      State=recording.State
                                                            }
                                                  };
                                                 listing.Add(meetingRecording);

                                        }
                                        response.Data = listing;
                                        if (listing.Count > 0)
                                        {
                                                  response.Status = true;
                                        }
                                        else
                                        {
                                                  response.Status = false;
                                                  response.Data = null;
                                                  response.Message = "recordings of given meeting id not found";
                                        }
                              }
                              else 
                              {
                                        response.Data = null;
                                        response.Status = false; 
                                        response.Message = "";
                              }
                              return Ok(response);
                    }
              
                    /// <summary>
                    /// Creates meeting recording instance
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("meeting-cloud-record")]
                    public async Task<ActionResult> GetVideoUploadUrl(MeetingRecordingUrlRequest request) 
                    {
                              var response = new StreamSDKResponse { };
                              if (request is null)
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              var recordings=await MeetingsRepository.GetMeetingRecordingByMeetingId(request.MeetingId);
                              var recording =recordings.Where(x=>x.State==RecordingStatus.ONGOING||x.State==RecordingStatus.NOTSTARTED).LastOrDefault();
                              if (recording is not null) 
                              {
                                        AppLog.Log("Sending previous recording session to user");
                                                  response.Data = new MeetingRecordingCreateResponse { 
                                                            RecordingEntity = new MeetingRecordingEntity
                                                  {
                                                            Id = recording.Id,
                                                            MeetingId = recording.MeetingId,
                                                            Duration = recording.Duration,
                                                            StartTime = recording.StartTime,
                                                            PassCode = recording.PassCode,
                                                            Title = recording.Title,
                                                            RecordingParticipantId = recording.RecordingParticipantId,
                                                            State = recording.State,
                                                            VideoUrl=recording.VideoUrl,
                                                            UploadId=recording.UploadId,
                                                            EndTime=recording.EndTime,
                                                  }
                                                  };
                                                  AppLog.Log(JsonSerializer.Serialize(response.Data));
                                                  response.Status = true;
                                                  response.Message = "success";
                                                  return Ok(response);
                                        
                              }
                       
                              var meetingRecording = new MeetingRecordingEntity
                              {
                                        Id=Guid.NewGuid().ToString(),
                                        MeetingId = request.MeetingId,
                                        Duration = 0.0,
                                        StartTime= DateTime.UtcNow,
                                        PassCode= meeting.PassCode,
                                        Title= request.RecordingTitle,
                                        RecordingParticipantId=request.ParticipantId,
                                        State=RecordingStatus.ONGOING
                              };
                        
                              var provider = _videoStorageProviders.Current;
                              var uploadTarget = await provider.CreateRecordingAsync(meetingRecording.Id, meetingRecording.Title ?? $"Meeting {meeting.Id}");
                              meetingRecording.AssetId = uploadTarget.AssetId;
                              meetingRecording.VideoUrl = uploadTarget.PlaybackUrl;
                              meetingRecording.UploadId = uploadTarget.UploadId;
                              meetingRecording.PlaybackId = uploadTarget.PlaybackId;
                              response.Data = new MeetingRecordingCreateResponse { RecordingEntity = meetingRecording };
                              response.Status = true;
                              response.Message = "success";
                              await MeetingsRepository.AddMeetingRecording(meetingRecording);
                              return Ok(response);
                    }
                    /// <summary>
                    /// Confirms the completion of a recording by a client 
                    /// </summary>
                    /// <param name="recordingid"></param>
                    /// <returns></returns>
                    [HttpPost("meeting-cloud-record-complete")]
                    public async Task<ActionResult> PatchRecordComplete(string recordingid) 
                    {
                              var recording = await MeetingsRepository.GetMeetingRecording(recordingid);
                              AppLog.Log("Meeting restored ...");
                              recording.EndTime = DateTime.UtcNow;
                              //recording.Duration = (recording.EndTime - recording.StartTime).TotalSeconds;
                              recording.State = RecordingStatus.COMPLETE;
                              await MeetingsRepository.UpdateMeetingRecording(recording);
                              return Ok();
                    }
                    /// <summary>
                    /// Checks whether the meeting host is active
                    /// </summary>
                    /// <param name="meetingid"></param>
                    /// <returns></returns>
                    [HttpGet("meeting-host-active")]
                    public async Task<ActionResult> IsMeetingHostActive([FromQuery]string meetingid) 
                    {
                              var streamresponse = new StreamSDKResponse() { Data = false, Message = $"no meeting of id {meetingid}" ,Status=false};
                              var meeting=await MeetingsRepository.GetMeeting(meetingid);
                              if(meeting is null) 
                              {
                                        streamresponse.Status = false;
                              }
                              else 
                              {
                                        streamresponse.Status=true;
                                        streamresponse.Message = string.Empty;
                                        var meetingParticipant = await MeetingsRepository.GetUserMeetingParticipants(meetingid);
                                        streamresponse.Data = meetingParticipant.Where(x => x.UserId == meeting.HostId).Count() > 0;
                                        
                              }
                             
                              return Ok(streamresponse);
                    }
                    /// <summary>
                    /// Get a meeting
                    /// </summary>
                    /// <param name="meetingId"></param>
                    /// <returns></returns>
                    [HttpGet("meeting")]
                 //   [Authorize(Roles = "Client,User,Admin")]
                    public async Task<ActionResult> GetMeeting([FromQuery]string meetingId)
                    {
                              var cacheKey = $"meeting:{meetingId}";
                              var meetingSettingsCacheKey = $"meetingSettings:{meetingId}";
                              var stopWatch = Stopwatch.StartNew();
                              Console.WriteLine("Executing GetMeeting on Server");
                              if (MemoryCache.TryGetValue(cacheKey,out IMeeting meeting)==false) 
                              {
                                        stopWatch.Restart();
                                        meeting = await MeetingsRepository.GetMeeting(meetingId);
                                        stopWatch.Stop();
                                       Console.WriteLine($"Fetching meeting took : , {stopWatch.ElapsedMilliseconds}ms");
                              }
                              if (MemoryCache.TryGetValue(meetingSettingsCacheKey, out IMeetingSettings meetingSettings) == false)
                              {
                                        stopWatch.Restart();
                                        meetingSettings = await MeetingsRepository.GetMeetingSettings(meetingId);
                                        stopWatch.Stop();
                                       Console.WriteLine($"Fetching meetingSettings took : , {stopWatch.ElapsedMilliseconds}ms");
                              }
                              stopWatch.Restart();
                              var participants=await MeetingsRepository.GetUserMeetingParticipants(meetingId);
                              stopWatch.Stop();
                             Console.WriteLine($"Fetching participants took : , {stopWatch.ElapsedMilliseconds}ms");
                              var response = new MeetingProfileResponse
                              {
                                        Meeting  = new MeetingEntity
                                        {
                                                  Title = meeting.Title,
                                                  ChatRoomId = meeting.ChatRoomId,
                                                  Description = meeting.Description,
                                                  Duration = meeting.Duration,
                                                  EndTime = meeting.EndTime,
                                                  HostId = meeting.HostId,
                                                  Id = meeting.Id,
                                                  NumParticipants = meeting.NumParticipants,
                                                  PassCode = meeting.PassCode,
                                                  ShareUrl = meeting.ShareUrl,
                                                  StartTime = meeting.StartTime,
                                                  TimeStamp = meeting.TimeStamp,
                                                  IsHostFirstProtocol = meeting.IsHostFirstProtocol,

                                        },
                                        MeetingSettings =new MeetingSettings
                                        {
                                                  Id = meetingSettings.Id,
                                                  MeetingId = meetingSettings.MeetingId,
                                                  AudioEnabled = meetingSettings.AudioEnabled,
                                                  HandRaisingEnabled = meetingSettings.HandRaisingEnabled,
                                                  JoiningCriteria = meetingSettings.JoiningCriteria,
                                                  RecordEnabled = meetingSettings.RecordEnabled,
                                                  VideoEnabled = meetingSettings.VideoEnabled,
                                                  MeetingChatMode = meetingSettings.MeetingChatMode,
                                                  ScreenEnabled = meetingSettings.ScreenEnabled
                                        },
                                        Participants=participants.Select(participant =>
                                        new MeetingParticipantEntity
                                        {
                                                  Id = participant.Id,
                                                  Camera = participant.Camera,
                                                  Email = participant.Email,
                                                  JoinTimeStamp = participant.JoinTimeStamp,
                                                  MeetingId = participant.MeetingId,
                                                  Mic = participant.Mic,
                                                  Screen = participant.Screen,
                                                  UserId = participant.UserId,
                                                  UserName = participant.UserName,
                                                  SDPOffer = participant.SDPOffer
                                        }).ToList()
                              };
                              MemoryCache.Set(cacheKey,meeting,TimeSpan.FromHours(2));
                              MemoryCache.Set(meetingSettingsCacheKey, meetingSettings, TimeSpan.FromHours(2));
                              return Ok(new StreamSDKResponse { Data = response,Message="meeting found.",Status=true });
                    }
                    /// <summary>
                    /// Verify that a meeting of {id} has a {password} o 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns>the meeting else null</returns>
                    [HttpPost("meeting-verify")]
                  //  [Authorize]
                    public async Task<IActionResult> MeetingVerify(MeetingVerificationRequest request) 
                    {
                              AppLog.Log("Called Http Post meeting-verify");
                              var meeting =await MeetingsRepository.GetMeeting(request.MeetingCode);
                              var response = new StreamSDKResponse { };
                              if (request is null)
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }
                              if (meeting is null) 
                              {
                                        meeting = await MeetingsRepository.GetMeetingFromCode(request.MeetingCode);
                              }
                              AppLog.Log(1);
                              if (meeting is not null)
                              {
                                        AppLog.Log(" Meeting found");
                                        AppLog.Log(JsonSerializer.Serialize(meeting));
                                        if (BCrypt.Net.BCrypt.Verify(request.MeetingPassCode, meeting.PassCode))
                                        {
                                                  AppLog.Log("Pasword found");
                                                  return Ok(new StreamSDKResponse { Message = "meeting exists",
                                                            Data =new MeetingEntity
                                                            {
                                                                      Title=meeting.Title,
                                                                      ChatRoomId=meeting.ChatRoomId,
                                                                      Description=meeting.Description,
                                                                      Duration= meeting.Duration,
                                                                      EndTime= meeting.EndTime,
                                                                      HostId = meeting.HostId,
                                                                      Id= meeting.Id,
                                                                      NumParticipants= meeting.NumParticipants,
                                                                      PassCode=meeting.PassCode,
                                                                      ShareUrl=meeting.ShareUrl,
                                                                      StartTime=meeting.StartTime,
                                                                      TimeStamp=meeting.TimeStamp,
                                                            }, 
                                                            Status = true });
                                        }
                                        else 
                                        {
                                                  AppLog.Log("Meeting invalid password");
                                                  return Ok(new StreamSDKResponse { Message = "meeting exists", Data = "invalid meeting password.", Status = false });
                                        }
                              }
                              else 
                              {
                                        AppLog.Log("Meeting Not found");
                                        return Ok(new StreamSDKResponse { Message = $"meeting of meeting code {request.MeetingCode} does not exist", Data = false, Status = false });
                              }
                    }


                    /// <summary>
                    /// Deletes the meeting of the given id
                    /// </summary>
                    /// <param name="id"></param>
                    /// <returns></returns>
                    [HttpDelete("meeting-delete/{id}")]
                    public async Task<ActionResult> DeleteMeeting(string  id)
                    {
                              var response = new StreamSDKResponse { };

                              var meeting=await MeetingsRepository.GetMeeting(id);
                              if(meeting is null) 
                              {
                                        response.Message = $"no meeting of id {id} exists";
                                        return Ok(response);
                              }
            else
            {
                                       await MeetingsRepository.DeleteMeeting(id);
                                        response.Status = true;
                                        response.Message = "successfully deleted meeting";
            }
            return Ok(response);
                    }
                    /// <summary>
                    /// Update a meeting 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPatch("meeting-patch")]
                    public async Task<ActionResult> UpdateMeeting(MeetingUpdateRequest request) 
                    {

                              var response = new StreamSDKResponse { Data = new { } };
                              if (request is null) 
                              {
                                        response.Message = "Error , request body is null";
                                        return Ok(response);
                              }
                           var  meeting=  await MeetingsRepository.GetMeeting(request.Meeting.Id);
                              if (meeting is null)
                              {
                                        response.Message = $"No meeting of id {request.Meeting.Id} exists";
               
                              }
                              else
                              {
                                        response.Status = true;
                                        response.Message = "successfully updated meeting";
                                        response.Data = null;
                                        await MeetingsRepository.UpdateMeeting(request.Meeting);
                              }
                              return Ok(response);
                    }

                    [HttpPost("mux-webhook")]
                    [AllowAnonymous]
                    public async Task<ActionResult> MuxWebHook()
                    {
                              string signingSecret = Configuration.GetValue<string>("MUX:WebhookSigningSecret");
                              // verify the webhook signature here
                              var muxSignature = Request.Headers["Mux-Signature"].ToString();
                              var contenttype = Request.Headers["Content-Type"];
                              //AppLog.Log($"Content type : {contenttype}");
                              //AppLog.Log("encoding :" + encoding);
                           //   AppLog.Log($"Headers  :{JsonSerializer.Serialize(Request.Headers.ToList())}");
                              using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                              var rawBody = await reader.ReadToEndAsync();
                              //AppLog.Log($"raw body{ rawBody }");
                              // Verify
                        /*      if (!VerifyMuxSignature(rawBody, muxSignature, signingSecret))
                              {
                                        return Unauthorized("Invalid signature");
                              }*/
                              JObject payload = JObject.Parse(rawBody);

                              string type = payload["type"]?.ToString();
                              AppLog.Log($"type {type}");
                              // Deserialize the JSON payload
                              var muxEvent = JsonSerializer.Deserialize<MuxEvent>(rawBody);
                              //AppLog.Log(JsonSerializer.Serialize(muxEvent));
                              //AppLog.Log("Received from mux: ", type);
                              // Process the event based on its type
                              string uploadid=string.Empty;
                              string assetid = string.Empty;
                              switch (type)
                              {
                                        case "video.asset.ready":
                                                  // Handle asset ready event
                                                   uploadid = payload["data"]["upload_id"].ToString();
                                                  AppLog.Log($"Upload id uploadid {uploadid}\n");
                                                  var recording = await MeetingsRepository.GetMeetingRecordingByUploadId(uploadid);
                                                  if (recording is not null)
                                                  {
                                                            AppLog.Log("Recording found");
                                                            var data = ConfirmRecordingAsset(recording);
                                                            recording.State = RecordingStatus.READY;
                                                            await MeetingsRepository.UpdateMeetingRecording(recording);

                                                            var recordings = await MeetingsRepository.GetMeetingRecordingByMeetingId(recording.MeetingId);
                                                            
                                                            recordings = recordings.Where(x => x.State == RecordingStatus.READY && x.PlaybackId!=string.Empty).ToList();
                                                            AppLog.Log($"Recordings available : {JsonSerializer.Serialize(recordings)} {recordings.Count} {recordings.Count>1}");
                                                       /*     if (recordings.Count > 1) 
                                                            {

                                                                      var recordingSession=new MeetingRecordingEntity { MeetingId=recording.MeetingId,PlaybackId=recording.PlaybackId,RecordingParticipantId=recording.RecordingParticipantId,Id=Guid.NewGuid().ToString(),State=RecordingStatus.NOTSTARTED };
                                                                      AppLog.Log(111);
                                                                      var createupload = await CreateRecordingUpload(recordingSession.Id);
                                                                      recordingSession.VideoUrl = createupload.Data.Url;
                                                                      recordingSession.UploadId = createupload.Data.Id;
                                                                      AppLog.Log(222);
                                                                      await MeetingsRepository.AddMeetingRecording(recordingSession);
                                                                      AppLog.Log(333);
                                                                      RecordSessionService.AddStreamProcessor(recording.MeetingId, recordings.Select(x => x.PlaybackId).ToList(),createupload.Data.Url);
                                                            }*/
                                                  }
                                                  break;
                                        case "video.asset.deleted":
                                                  
                                                   assetid = payload["object"]["id"].ToString();
                                                  AppLog.Log($"Deleting asset {assetid}");
                                                  recording = await MeetingsRepository.GetMeetingRecordingByAssetId(assetid);
                                                  if (recording is not null)
                                                  {
                                                            await MeetingsRepository.DeleteMeetingRecording(recording.Id);
                                                  }
                                                  break;
                                        case "video.live_stream.active":
                                                  // Handle live stream active event
                                                  break;
                                        // Add more cases as needed
                                        default:
                                                  // Handle other event types
                                                  break;
                              }
                            
                              return Ok();
                    }
                    /// <summary>
                    /// Called to confirm end of recording session in client
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("recordingstream-close")]
                    public async Task<ActionResult> StreamUploadClose([FromBody] RecordingCompleteRequest request ) 
                    {
                              var recording = await MeetingsRepository.GetMeetingRecording(request.RecordingId);
                              if (recording is not null)
                              {
                                        recording.EndTime = DateTime.UtcNow;
                                        recording.State = RecordingStatus.COMPLETE;
                                        await MeetingsRepository.UpdateMeetingRecording(recording);
                                        return Ok(new StreamSDKResponse { Status = true });
                              }
                              else 
                              {
                                        return Ok(new StreamSDKResponse { Status = false,Message=$"recording of id {request.RecordingId} does not exist" });
                              }
                    }
                    /// <summary>
                    /// Get a user as a client or as an already authenticated user
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Client,User")]
                    [AllowAnonymous]
                    [HttpPost("get-participant")]
                    public async Task<IActionResult> UserFetch(ParticipantFetchRequest request)
                    {
                              AppLog.Log(JsonSerializer.Serialize(request));
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var response = new StreamSDKResponse { };
                              if (user is null || user == null)
                              {
                                        AppLog.Log($"user of id {request.UserId} could not be found");
                                        /*response.Message = "Invalid username,email or password";
                                        response.Status = false;
                                        response.Data = null;
                                        return Ok(response);*/
                                        user=await UserRepository.GetUserbyUserName(request.UserName);
                                        if (user is null || user == null)
                                        {
                                                  user = await UserRepository.GetUserbyUserName(request.UserId);
                                                  if (user is null || user == null)
                                                  {
                                                            user = new UserEntity { Id = Guid.NewGuid().ToString(), UserName = await GenerateUniqueAnonymousUserNameAsync(), Email = string.Empty, IsVerified = false, TimeStamp = DateTime.UtcNow, Role = "anonymous-user" };
                                                            await UserRepository.AddUser(user);
                                                  }
                                        }

                              }

                              
                                        response.Message = "Successfully logged in";
                                        response.Status = true;
                                        var jsonToken = GenerateJsonToken(user);
                                        var data = new UserFetchResponse
                                        {
                                                  JwtToken = jsonToken,
                                                  User = new UserEntity
                                                  {
                                                            UserName = user.UserName,
                                                            Email = user.Email,
                                                            EmailVerificationCode = user.EmailVerificationCode,
                                                            Id = user.Id,
                                                            IsVerified = user.IsVerified,
                                                            PassCode = user.PassCode,
                                                            Phone = user.Phone,
                                                            ProfileUrl = user.ProfileUrl,
                                                            Subscription = user.Subscription,
                                                            TimeStamp = user.TimeStamp,
                                                  }
                                        };
                                        response.Data = data;
                                        var cookieOptions = new CookieOptions
                                        {
                                                  HttpOnly = true, // Prevent JavaScript access (protects against XSS)
                                                  Secure = true,   // Ensure it's sent over HTTPS
                                                  SameSite = SameSiteMode.Strict,
                                                  Expires = DateTime.UtcNow.AddHours(1)
                                        };
                                        Response.Cookies.Append("access_token", jsonToken, cookieOptions);
                              

                              return Ok(response);
                    }

                    private async Task<string> GenerateUniqueAnonymousUserNameAsync()
                    {
                              // Keep the persistent UserEntity.Id as the real identity. This is
                              // only a unique display code and is intentionally independent of
                              // request.UserId so common prefixes cannot create duplicate labels.
                              for (var attempt = 0; attempt < 8; attempt++)
                              {
                                        var candidate = $"USR-{Guid.NewGuid().ToString("N")[..16].ToUpperInvariant()}";
                                        if (await UserRepository.GetUserbyUserName(candidate) is null)
                                        {
                                                  return candidate;
                                        }
                              }

                              // A full GUID suffix makes an accidental collision vanishingly unlikely
                              // even if an existing username lookup is temporarily inconsistent.
                              return $"USR-{Guid.NewGuid():N}".ToUpperInvariant();
                    }
                    
                    private string GenerateJsonToken(IUser user)
                    {
                              var jwtSettings = Configuration.GetSection("JwtSettings");
                              var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]));
                              var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

                              var claims = new[]
                              {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.UserName),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Role, "User")  // Add any custom claims
        };

                              var token = new JwtSecurityToken(
                                  issuer: jwtSettings["Issuer"],
                                  audience: jwtSettings["Audience"],
                                  claims: claims,
                                  expires: DateTime.UtcNow.AddMinutes(Convert.ToDouble(jwtSettings["ExpiryMinutes"])),
                                  signingCredentials: credentials
                              );

                              return new JwtSecurityTokenHandler().WriteToken(token);
                    }

                    private async Task<MuxUploadResponse> CreateRecordingUpload(string recordingid) 
                    {
                              HttpClient httpClient = new HttpClient();
                              string muxTokenId = Configuration.GetValue<string>("MUX:MUX_TOKEN_ID");       
                              string muxTokenSecret = Configuration.GetValue<string>("MUX:MUX_TOKEN_SECRET");
                              string url = "https://api.mux.com/video/v1/uploads";
                              AppLog.Log($" Token-Id : {muxTokenId} |  Token-Secret {muxTokenSecret}");
                              var requestData = new
                              {
                                        new_asset_settings = new
                                        {
                                                  id = recordingid,
                                                  playback_policy = new[] { "public" },
                                                  video_quality = "plus",
                                                  max_resolution_tier="1080p"
                                        },
                                        cors_origin = "https://trechto.com"
                              };

                              string jsonPayload = JsonSerializer.Serialize(requestData);
                              var requestContent = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                              // Add Basic Auth header
                              var authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{muxTokenId}:{muxTokenSecret}"));
                              httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);

                              // Send POST request
                              HttpResponseMessage response = await httpClient.PostAsync(url, requestContent);
                              // Read and display response
                              string responseContent = await response.Content.ReadAsStringAsync();
                              var responseObject = JsonSerializer.Deserialize<MuxUploadResponse>(responseContent);
                              AppLog.Log($"Response url: {responseContent} ");
                              return responseObject;
                    }

                    private async Task<MuxUploadResponse> GetRecordingUpload(string uploadId) 
                    {
                              string muxTokenId = Configuration.GetValue<string>("MUX:MUX_TOKEN_ID");       
                              string muxTokenSecret = Configuration.GetValue<string>("MUX:MUX_TOKEN_SECRET"); 
                              string url = $"https://api.mux.com/video/v1/uploads/{uploadId}";
                              using var httpClient = new HttpClient();
                              // Add Basic Auth header
                              var authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{muxTokenId}:{muxTokenSecret}"));
                              httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);

                              // Send GET request
                              HttpResponseMessage response = await httpClient.GetAsync(url);

                              // Read and display response
                              string responseContent = await response.Content.ReadAsStringAsync();
                              AppLog.Log(responseContent);
                              return JsonSerializer.Deserialize<MuxUploadResponse>(responseContent);
                    }

                    private async Task<MuxAsset> GetRecordingAssetFromUploadId(string uploadid) 
                    {
                              
                              var muxUpload = await GetRecordingUpload(uploadid);
                              AppLog.Log($"Recording Upload {uploadid} {JsonSerializer.Serialize(muxUpload)}");

                              if (muxUpload.Data is null)
                              {
                                        return new MuxAsset();
                              }
                              if (muxUpload.Data.AssetId is null || muxUpload.Data.AssetId == string.Empty)
                              {
                                        AppLog.Log($"Recording Upload {uploadid} has no asset id");
                                        return new MuxAsset();
                              }
                              var assetId = muxUpload.Data.AssetId;

                              var asset = await GetRecordingAsset(assetId);
                              return asset;
                    }
                   
                    private  async Task<MuxAsset> GetRecordingAsset(string assetid) 
                    {
                              string muxTokenId = Configuration.GetValue<string>("MUX:MUX_TOKEN_ID");      
                              string muxTokenSecret = Configuration.GetValue<string>("MUX:MUX_TOKEN_SECRET"); 
                              string url = $"https://api.mux.com/video/v1/assets/{assetid}";

                              using var httpClient = new HttpClient();
                              var authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{muxTokenId}:{muxTokenSecret}"));
                              httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);

                              HttpResponseMessage response = await httpClient.GetAsync(url);
                              string responseContent = await response.Content.ReadAsStringAsync();
                              
                              AppLog.Log($"Data is :{responseContent}: to serialize to  {JsonSerializer.Serialize(new MuxAssetResponse { })} of MuxAssetResponse");
                              
                              try
                              {
                                        var assetResponse = JsonSerializer.Deserialize<MuxAssetResponse>(responseContent);
                                        AppLog.Log($"Asset received! {JsonSerializer.Serialize(assetResponse.Data)}");
                                        return assetResponse.Data;
                              }
                              catch 
                              {
                                        
                                        var assetResponse = JsonSerializer.Deserialize<MuxAssetListResponse>(responseContent);
                                        AppLog.Log($"Asset received! {JsonSerializer.Serialize(assetResponse.Data)}");
                                        return assetResponse.Data.LastOrDefault();
                              }

                    
                    }
                    
                    private async Task<IMeetingRecording> ConfirmRecordingAsset(IMeetingRecording recording)
                    {
                              if (recording is null) return recording;
                              var provider = _videoStorageProviders.GetForRecording(recording.VideoUrl);
                              if (provider.Name.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase))
                              {
                                        var videoId = !string.IsNullOrWhiteSpace(recording.UploadId)
                                                  ? recording.UploadId
                                                  : recording.AssetId;
                                        var status = await provider.GetAssetStatusAsync(videoId);
                                        if (status is null) return recording;
                                        if (status.IsFailed)
                                        {
                                                  AppLog.Log($"Bunny Stream reports recording {recording.Id} failed processing (status {status.StatusCode}).");
                                                  return recording;
                                        }
                                        if (status.IsReady)
                                        {
                                                  recording.State = RecordingStatus.READY;
                                                  recording.Duration = status.DurationSeconds;
                                                  recording.AssetId = videoId;
                                                  recording.PlaybackId = videoId;
                                                  await MeetingsRepository.UpdateMeetingRecording(recording);
                                        }
                                        return recording;
                              }

                              MuxAsset asset;
                              if (string.IsNullOrWhiteSpace(recording.AssetId))
                                        asset = await GetRecordingAssetFromUploadId(recording.UploadId);
                              else if (string.IsNullOrWhiteSpace(recording.PlaybackId))
                                        asset = await GetRecordingAsset(recording.AssetId);
                              else
                                        return recording;

                              if (asset is null || string.IsNullOrWhiteSpace(asset.Id)) return recording;
                              recording.AssetId = asset.Id;
                              recording.Duration = asset.Duration;
                              recording.State = RecordingStatus.READY;
                              recording.PlaybackId = asset.PlaybackIds?.FirstOrDefault()?.Id ?? string.Empty;
                              if (string.IsNullOrWhiteSpace(recording.PlaybackId))
                                        recording.PlaybackId = await CreatePublicPlaybackId(asset.Id);
                              await MeetingsRepository.UpdateMeetingRecording(recording);
                              return recording;
                    }
                    
                    // Legacy Mux recordings may not have a public playback ID yet. Keep this
                    // controller helper local to the server; the Razor component helper is not
                    // visible from controllers.
                    private async Task<string> CreatePublicPlaybackId(string assetId)
                    {
                              var tokenId = Configuration["MUX:MUX_TOKEN_ID"];
                              var tokenSecret = Configuration["MUX:MUX_TOKEN_SECRET"];
                              if (string.IsNullOrWhiteSpace(tokenId) || string.IsNullOrWhiteSpace(tokenSecret) || string.IsNullOrWhiteSpace(assetId))
                                        return string.Empty;

                              var client = _httpClientFactory.CreateClient("MuxVideoStorage");
                              using var request = new HttpRequestMessage(HttpMethod.Post,
                                        $"https://api.mux.com/video/v1/assets/{Uri.EscapeDataString(assetId)}/playback-ids");
                              var auth = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{tokenId}:{tokenSecret}"));
                              request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
                              request.Content = new StringContent(JsonSerializer.Serialize(new { policy = "public" }), Encoding.UTF8, "application/json");

                              using var response = await client.SendAsync(request);
                              var responseBody = await response.Content.ReadAsStringAsync();
                              if (!response.IsSuccessStatusCode)
                              {
                                        AppLog.Log($"Could not create a public playback ID for Mux asset {assetId}: {(int)response.StatusCode} {responseBody}");
                                        return string.Empty;
                              }

                              using var document = JsonDocument.Parse(responseBody);
                              return document.RootElement.TryGetProperty("data", out var data) &&
                                        data.TryGetProperty("id", out var id)
                                        ? id.GetString() ?? string.Empty
                                        : string.Empty;
                    }

                    private  bool VerifyMuxSignature(string rawBody, string signatureHeader, string signingSecret)
                    {
                              // Extract timestamp and signature from the header
                              var parts = signatureHeader.Split(',');
                              var timestampPart = parts.FirstOrDefault(p => p.StartsWith("t="));
                              var signaturePart = parts.FirstOrDefault(p => p.StartsWith("v1="));

                              if (timestampPart == null || signaturePart == null)
                              {
                                        return false;
                              }

                              var timestamp = timestampPart.Substring(2);
                              var signature = signaturePart.Substring(3);

                              // Compute the expected signature
                              var payload = $"{timestamp}.{rawBody}";
                              using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingSecret));
                              var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                              var expectedSignature = BitConverter.ToString(hash).Replace("-", "").ToLower();

                              // Compare signatures
                              return expectedSignature == signature;
                    }
                    /* [HttpPost]
                     public async Task<IActionResult> CreateMeetingSchedule(MeetingScheduleRequest meeting)
                     {
                               return Ok();

                     }*/

          }
}
