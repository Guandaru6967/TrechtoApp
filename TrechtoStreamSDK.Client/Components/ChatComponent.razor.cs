using Microsoft.AspNetCore.Components;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.Service;
using StreamingSDK.Domain.Interfaces;
using System.Reflection;
using System.Text.Json;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Components
{
          public partial class ChatComponent
          {
                    protected override  void OnInitialized()
                    {
                              base.OnInitialized();
                              MeetingService.OnChatMessage += OnChatMessage;
                    }

                    private void OnChatMessage(object? sender, EventArgs e)
                    {
                              StateHasChanged();
                    }

                    [Inject]
                    public MeetingRoomService MeetingService { get; set; }

                    [Inject]
                    public MeetingViewModel ViewModel { get; set; }

                    public string TextMessage { get; set; } = string.Empty;
              
                    public async Task SendMessage()
                    {
                              if (TextMessage == string.Empty || TextMessage is null)
                              {
                                        return;
                              }
                              if (ViewModel.MeetingSettings.MeetingChatMode == MeetingChatMode.ALL)
                              {
                                        var request = new SendMessageRequest
                                        {
                                                  ChatRoomId = ViewModel.Meeting.ChatRoomId,
                                                  MeetingId = ViewModel.Meeting.Id,
                                                  Message = TextMessage,
                                                  SenderId = ViewModel.MeetingParticipant.Id,
                                                  SenderUserName = ViewModel.MeetingParticipant.UserName,
                                                  Timestamp = DateTimeOffset.UtcNow
                                        };
                                        Console.WriteLine($"Sending chat message! \n {JsonSerializer.Serialize(request)}");

                                        await MeetingService.SendMessageRequest(request);

                              }
                              else if (ViewModel.MeetingSettings.MeetingChatMode == MeetingChatMode.HOSTONLY)
                              {


                                        if (ViewModel.MeetingParticipant.Id == ViewModel.Meeting.HostId)
                                        {
                                                  var request = new SendMessageRequest
                                                  {
                                                            ChatRoomId = ViewModel.Meeting.ChatRoomId,
                                                            MeetingId = ViewModel.Meeting.Id,
                                                            Message = TextMessage,
                                                            SenderId = ViewModel.MeetingParticipant.Id,
                                                            SenderUserName = ViewModel.MeetingParticipant.UserName,
                                                            Timestamp = DateTimeOffset.UtcNow
                                                  };
                                                  await MeetingService.SendMessageRequest(request);
                                                  Console.WriteLine($"Sending chat message to  all users by host ! \n {JsonSerializer.Serialize(request)}");
                                        }
                                        else
                                        {
                                                  var request = new MessageHostRequest
                                                  {
                                                            ChatRoomId = ViewModel.Meeting.ChatRoomId,
                                                            MeetingId = ViewModel.Meeting.Id,
                                                            Message = TextMessage,
                                                            SenderId = ViewModel.MeetingParticipant.Id,
                                                            SenderUserName = ViewModel.MeetingParticipant.UserName,
                                                            HostId = ViewModel.Meeting.HostId,
                                                            Timestamp = DateTimeOffset.UtcNow
                                                  };
                                                  await MeetingService.SendMessageToHost(request);
                                                  Console.WriteLine($"Sending chat message to host ! \n {JsonSerializer.Serialize(request)}");
                                        }
                              }
                              TextMessage = string.Empty;
                             
                    }
                    public async Task ToggleChat()
                    {
                              Console.WriteLine($"ChatActive : {ViewModel.IsChatActive}");
                                  

                              if (ViewModel.IsChatActive == false)
                              {
                                        ViewModel.HasNewMeessage = false;
                              }
                              //await JSModule.InvokeVoidAsync("toggleChat");
                              ViewModel.IsChatActive = !ViewModel.IsChatActive;
                              //await JSModule.InvokeVoidAsync("toggleChat");
                              await InvokeAsync(StateHasChanged);
                    

          }
          }
}
