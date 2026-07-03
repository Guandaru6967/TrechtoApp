using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using StreamingSDK.Application.Repository.Implementation;
using StreamingSDK.Application.Repository.Schema;
using StreamingSDK.Application.Service;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using StreamingSDK.Domain.IService;
using System;
using System.Diagnostics;
using System.Text.Json;

namespace TrechtoStreamSDK.Components.Pages
{
          public partial  class Home
          {
                    bool MeetingCreate { get; set; } = false;
                    [Inject]
                    IJSRuntime JSInterop { get; set; }
                    [CascadingParameter]
                    HttpContext? HttpContext { get; set; }
                    public string MeetingCode { get; set; } = string.Empty;
                    [Inject]
                    IMeetingsRepository MeetingRepository { get; set; }
                    [Inject]
                    IUserRepository UserRepository { get; set; }
                    IMeetingService MeetService { get; set; }
                    [Inject]
                    NavigationManager NavManager { get; set; }

                    protected override void OnInitialized()
                    {
                              base.OnInitialized();
                              Debug.WriteLine("Initializing..");
                              MeetService = new MeetingService(MeetingRepository, UserRepository);
                              Debug.WriteLine("Initialized");
                    }
                    public string GenerateMeetingCode()
                    {
                              const string Characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
                              Random _random = new Random();
                              var GenerateRandomString = (int length) =>
                              {
                                        return new string(Enumerable.Range(0, length)
                                            .Select(_ => Characters[_random.Next(Characters.Length)])
                                            .ToArray());
                              };
                              var GenerateMeetingCode = () =>
                              {
                                        return string.Join("-", Enumerable.Range(0, 3)
                                            .Select(_ => GenerateRandomString(3)));
                              };
                              return GenerateMeetingCode().ToLower();


                    }
                    private void ShowMatchOptions()
                    {
                              Debug.WriteLine("Showing match options");
                              MeetingCreate = true;
                              StateHasChanged();
                    }
                    private void CloseMatchOptions()
                    {
                              MeetingCreate = false;
                    }
                    public async Task GenerateMeetingPassWord()
                    {
                              MeetSession.Meeting.PassCode = Guid.NewGuid().ToString().Replace("-", "");
                              //var navigator = BlazorJS.InvokeVoid();
                    }
                    public async Task<MeetingProfile> CreateMeeting(IMeeting meeting, IMeetingSettings meetingSettings, string hostId)
                    {
                              var meetingCode = GenerateMeetingCode();
                              var hashedPasscode = BCrypt.Net.BCrypt.HashPassword(meeting.PassCode);
                              var meetingEntity = new MeetingSchema
                              {
                                        Title = meeting.Title,
                                        Id = Guid.NewGuid().ToString(),
                                        StartTime = meeting.StartTime,
                                        ChatRoomId = Guid.NewGuid().ToString(),
                                        Description = meeting.Description,
                                        Duration = meeting.Duration,
                                        HostId = meeting.HostId,
                                        NumParticipants = meeting.NumParticipants,
                                        PassCode = hashedPasscode,
                                        ShareUrl = meetingCode,
                                        TimeStamp = DateTime.UtcNow,
                                        EndTime = meeting.EndTime,
                                        IsHostFirstProtocol = meeting.IsHostFirstProtocol

                              };
                              var meetingSettingsEntity = new MeetingSettingsSchema()
                              {
                                        Id = Guid.NewGuid().ToString(),
                                        MeetingId = meetingEntity.Id,
                                        AudioEnabled = meetingSettings.AudioEnabled,
                                        HandRaisingEnabled = meetingSettings.HandRaisingEnabled,
                                        JoiningCriteria = meetingSettings.JoiningCriteria,
                                        RecordEnabled = meetingSettings.RecordEnabled,
                                        VideoEnabled = meetingSettings.VideoEnabled,
                                        MeetingChatMode = meetingSettings.MeetingChatMode,
                                        ScreenEnabled = meetingSettings.ScreenEnabled,


                              };
                              var chatRoom = new ChatRoomSchema()
                              {
                                        MeetingId = meetingEntity.Id,
                                        Id = meetingEntity.ChatRoomId,
                              };
                              var chatRoomMember = new ChatRoomMemberSchema()
                              {
                                        Id = Guid.NewGuid().ToString(),
                                        ChatRoomId = chatRoom.Id,
                                        MemberId = hostId
                              };

                              await MeetingRepository.AddMeeting(meetingEntity);
                              await MeetingRepository.AddMeetingSettings(meetingSettingsEntity);
                              await MeetingRepository.AddChatRoomMember(chatRoomMember);
                              await MeetingRepository.AddMeetingChatRoom(chatRoom);
                              return new MeetingProfile { Settings = meetingSettingsEntity, ChatRoom = chatRoom, Meeting = meetingEntity };
                    }

                    private async Task CreateStartMeeting()
                    {
                              var user =Guid.NewGuid().ToString().Replace("-", "").Substring(0, 5);
                              //Debug.WriteLine($"User is authenticated as {user} {JsonSerializer.Serialize(UserAuthService.Id)}");
                              var meeting = await MeetService.CreateMeeting(MeetSession.Meeting, MeetSession.MeetingSettings, user, NavManager.BaseUri);
                              MeetSession.Meeting.Id = meeting.Id;
                              MeetSession.Meeting.PassCode = meeting.PassCode;
                              if (user == string.Empty || user is null)
                              {
                                        user = Guid.NewGuid().ToString().Replace("-", "").Substring(0, 5);
                              }
                              
                              NavManager.NavigateTo($"meeting-session/{meeting.Id}/{user}");
                    }
                    private async void JoinMeeting()
                    {
                              Debug.WriteLine("Joining Meeting");
                              var meetingCode = MeetingCode.Replace(NavManager.BaseUri, "");
                              Debug.WriteLine(JsonSerializer.Serialize(meetingCode));
                              var meeting = await MeetingRepository.GetMeetingFromCode(meetingCode);
                              if (meeting is not null)
                              {
                                        if (MeetSession.MeetingParticipant.Id == string.Empty || MeetSession.MeetingParticipant.Id is null)
                                        {
                                                  var user = Guid.NewGuid().ToString().Replace("-", "").Substring(0, 5);
                                                  NavManager.NavigateTo($"meeting-session/{meeting.Id}?{user}");
                                        }
                                        else
                                        {
                                                  NavManager.NavigateTo($"meeting-session/{meeting.Id}/{MeetSession.MeetingParticipant.Id}");
                                        }
                              }
                    }
          }
}
