using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Interfaces;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Components
{
    public partial class ChatComponent : IDisposable
    {
        [Inject]
        public MeetingRoomService MeetingService { get; set; } = default!;

        [Inject]
        public MeetingViewModel ViewModel { get; set; } = default!;

        public string TextMessage { get; set; } = string.Empty;
        public string? ChatError { get; private set; }
        public bool IsSendingMessage { get; private set; }

        [Inject]
        public IJSRuntime JS { get; set; } = default!;

        private IJSObjectReference? _chatJs;
        private ElementReference _messageInput;

        protected override void OnInitialized()
        {
            base.OnInitialized();
            MeetingService.OnChatMessage += OnChatMessage;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            await base.OnAfterRenderAsync(firstRender);
            if (!firstRender)
                return;

            try
            {
                // Read the actual DOM value when Send is clicked. This avoids sending a stale
                // C# bind value when the browser input visibly contains newer text.
                _chatJs = await JS.InvokeAsync<IJSObjectReference>(
                    "import", "./Components/ChatComponent.razor.js");
            }
            catch (Exception ex)
            {
                AppLog.Log($"Chat input bridge initialization failed: {ex.Message}");
            }
        }

        private async Task<bool> RefreshDraftFromInputAsync()
        {
            if (_chatJs is null)
            {
                ChatError = "The chat input reader has not initialized. Refresh the meeting page and try again.";
                await InvokeAsync(StateHasChanged);
                return false;
            }

            try
            {
                // Read the actual input referenced by this component. @ref gives JavaScript
                // the exact composer element; sending does not depend on @bind being up to date.
                var inputValue = await _chatJs.InvokeAsync<string?>("readMessageInput", _messageInput);
                if (inputValue is null)
                {
                    ChatError = "The chat input could not be found. Refresh the meeting page and try again.";
                    await InvokeAsync(StateHasChanged);
                    return false;
                }

                TextMessage = inputValue;
                AppLog.Log($"[CHAT UI] Read live composer value; length={TextMessage.Length}.");
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Log($"Could not read chat input from DOM: {ex.Message}");
                ChatError = "The chat input could not be read. Refresh the meeting page and try again.";
                await InvokeAsync(StateHasChanged);
                return false;
            }
        }

        private void OnChatMessage(object? sender, EventArgs e)
        {
            // Hub callbacks run outside Blazor's renderer dispatcher. Marshal UI updates
            // back onto the renderer so receiving a message cannot fail before the panel rerenders.
            _ = InvokeAsync(StateHasChanged);
        }

        // Dedicated handler for the exact paper-plane icon in the chat composer.
        // It is also explicitly type=button in Razor, so it can never submit a page form.
        public async Task OnSendButtonClick()
        {
            AppLog.Log($"[CHAT UI] Send icon clicked; draft length={TextMessage?.Length ?? 0}.");
            await SendMessage();
        }


        public async Task SendMessage()
        {
            if (IsSendingMessage)
                return;

            // The visible input is the source of truth. Read it immediately before validation
            // and submission instead of assuming @bind has already propagated the last keystroke.
            if (!await RefreshDraftFromInputAsync())
                return;

            var messageText = TextMessage?.Trim();
            if (string.IsNullOrWhiteSpace(messageText))
            {
                ChatError = "Type a message before sending.";
                await InvokeAsync(StateHasChanged);
                return;
            }

            if (ViewModel.MeetingSettings.MeetingChatMode == MeetingChatMode.NONE)
            {
                ChatError = "Chat is disabled for this meeting.";
                await InvokeAsync(StateHasChanged);
                return;
            }

            IsSendingMessage = true;
            ChatError = null;
            AppLog.Log($"[CHAT] Sending according to mode {ViewModel.MeetingSettings.MeetingChatMode}.");
            try
            {
                var meeting = ViewModel.Meeting
                    ?? throw new InvalidOperationException("Meeting details are not loaded yet.");
                var participant = ViewModel.MeetingParticipant
                    ?? throw new InvalidOperationException("Your meeting participant details are not loaded yet.");

                var request = new SendMessageRequest
                {
                    ChatRoomId = meeting.ChatRoomId,
                    MeetingId = meeting.Id,
                    Message = messageText,
                    SenderId = participant.Id,
                    SenderUserName = participant.UserName,
                    Timestamp = DateTimeOffset.UtcNow
                };

                if (ViewModel.MeetingSettings.MeetingChatMode == MeetingChatMode.HOSTONLY &&
                    !string.Equals(participant.Id, meeting.HostId, StringComparison.Ordinal))
                {
                    // Members send only to the host. The hub routes this to the host's
                    // subscription group and echoes it to the member who sent it.
                    await MeetingService.SendMessageToHost(new MessageHostRequest
                    {
                        ChatRoomId = request.ChatRoomId,
                        HostId = meeting.HostId,
                        Message = request.Message,
                        SenderId = request.SenderId,
                        SenderUserName = request.SenderUserName,
                        Timestamp = request.Timestamp
                    });
                }
                else
                {
                    // ALL mode, and messages sent by the host in HOSTONLY mode, go to the room.
                    await MeetingService.SendMessageRequest(request);
                }

                TextMessage = string.Empty;
                ChatError = null;

                // Explicitly clear the browser input too. When the bind value was stale, Blazor's
                // diff may see the C# value as already empty and otherwise leave the typed DOM text.
                if (_chatJs is not null)
                {
                    try
                    {
                        await _chatJs.InvokeVoidAsync("clearMessageInput", _messageInput);
                    }
                    catch (Exception clearError)
                    {
                        AppLog.Log($"Message sent, but clearing the chat input failed: {clearError.Message}");
                    }
                }

                AppLog.Log("[CHAT] SignalR send invocation completed successfully.");
            }
            catch (Exception ex)
            {
                // Keep the draft visible when sending fails instead of silently discarding it.
                ChatError = $"Message not sent. {ex.Message}";
                AppLog.Log($"Chat send failed: {ex}");
            }
            finally
            {
                IsSendingMessage = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        public async Task ToggleChat()
        {
            AppLog.Log($"ChatActive : {ViewModel.IsChatActive}");
            if (!ViewModel.IsChatActive)
                ViewModel.HasNewMessage = false;

            ViewModel.IsChatActive = !ViewModel.IsChatActive;
            await InvokeAsync(StateHasChanged);
        }

        public void Dispose()
        {
            MeetingService.OnChatMessage -= OnChatMessage;
            if (_chatJs is not null)
                _ = DisposeChatModuleAsync(_chatJs);
        }

        private static async Task DisposeChatModuleAsync(IJSObjectReference module)
        {
            try
            {
                await module.DisposeAsync();
            }
            catch
            {
                // The browser may already be navigating away or disconnected.
            }
        }
    }
}
