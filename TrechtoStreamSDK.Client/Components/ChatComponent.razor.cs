using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using System.Net.Http;
using System.Net.Http.Headers;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Interfaces;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.Services.Models;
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

        private const long MaxAttachmentBytes = 25L * 1024L * 1024L;
        private const int MaxFilesPerSelection = 100;
        private IJSObjectReference? _chatJs;
        private DotNetObjectReference<ChatComponent>? _chatDotNet;
        private ElementReference _chatRoot;
        private ElementReference _messageInput;
        public List<ChatAttachmentInfo> ChatAttachments { get; private set; } = new();
        public bool IsUploadingAttachment { get; private set; }
        public bool IsLoadingAttachments { get; private set; }
        public bool CanUploadAttachments { get; private set; }
        public string? AttachmentError { get; private set; }
        public string? AttachmentSuccess { get; private set; }
        public string? DeletingAttachmentId { get; private set; }
        public bool HasNewAttachment { get; private set; }
        public ChatPanelTab ActiveTab { get; private set; } = ChatPanelTab.Messages;
        private bool _attachmentRefreshPending;

        public enum ChatPanelTab
        {
            Messages,
            Attachments
        }

        protected override void OnInitialized()
        {
            base.OnInitialized();
            MeetingService.OnChatMessage += OnChatMessage;
            MeetingService.OnChatAttachmentsChanged += OnChatAttachmentsChanged;
            MeetingService.OnChatAttachmentReceived += OnChatAttachmentReceived;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            await base.OnAfterRenderAsync(firstRender);

            if (_chatJs is null)
            {
                try
                {
                    _chatJs = await JS.InvokeAsync<IJSObjectReference>(
                        "import", "./Components/ChatComponent.razor.js");
                }
                catch (Exception ex)
                {
                    AppLog.Log($"Chat UI JavaScript initialization failed: {ex.Message}");
                }
            }

            if (_chatJs is not null && _chatDotNet is null)
                _chatDotNet = DotNetObjectReference.Create(this);

            if (firstRender)
            {
                // Attachment browsing works in every chat mode. Register realtime events
                // before loading the first attachment list.
                MeetingService.EnsureChatAttachmentNotificationsRegistered();
                await RefreshChatAttachments();
            }

            // The chat aside is conditionally rendered. Re-bind when it is opened again,
            // while the JS module makes this call idempotent for the same DOM element.
            if (ViewModel.IsChatActive && _chatJs is not null && _chatDotNet is not null)
            {
                try
                {
                    await _chatJs.InvokeVoidAsync("initializeChatPanel", _chatRoot, _chatDotNet);
                }
                catch (Exception ex)
                {
                    AppLog.Log($"Chat button event binding failed: {ex.Message}");
                }
            }
        }

        public async Task RefreshChatAttachments()
        {
            // If another upload notification arrives while the list is being fetched,
            // queue a follow-up fetch rather than dropping that notification.
            if (IsLoadingAttachments)
            {
                _attachmentRefreshPending = true;
                return;
            }

            do
            {
                _attachmentRefreshPending = false;
                IsLoadingAttachments = true;
                AttachmentError = null;
                try
                {
                    var result = await MeetingService.GetChatAttachments();
                    ChatAttachments = result.Attachments ?? new List<ChatAttachmentInfo>();
                    // Never trust the server's upload flag alone for UI visibility.
                    // HOSTONLY is enforced again against the current host/participant IDs.
                    CanUploadAttachments = result.CanUpload && IsUploadAllowedByCurrentMode;
                }
                catch (Exception ex)
                {
                    AppLog.Log($"Loading chat attachments failed: {ex.Message}");
                    AttachmentError = "Attachments could not be loaded. Check your meeting connection and refresh.";
                }
                finally
                {
                    IsLoadingAttachments = false;
                    await InvokeAsync(StateHasChanged);
                }
            }
            while (_attachmentRefreshPending);
        }

        private bool IsUploadAllowedByCurrentMode =>
            ViewModel.MeetingSettings.MeetingChatMode != MeetingChatMode.HOSTONLY ||
            (ViewModel.Meeting is not null && ViewModel.MeetingParticipant is not null &&
             string.Equals(ViewModel.MeetingParticipant.Id, ViewModel.Meeting.HostId, StringComparison.Ordinal));

        private void OnChatAttachmentsChanged(object? sender, EventArgs e)
        {
            // Uploads and deletions both refresh the list; only uploads from another
            // participant set the unread badge through OnChatAttachmentReceived.
            _ = InvokeAsync(RefreshChatAttachments);
        }

        private void OnChatAttachmentReceived(object? sender, EventArgs e)
        {
            _ = InvokeAsync(() =>
            {
                if (ActiveTab != ChatPanelTab.Attachments)
                    HasNewAttachment = true;

                StateHasChanged();
            });
        }

        [JSInvokable]
        public Task HandleChatPanelAction(string action, string? attachmentId)
        {
            return InvokeAsync(async () =>
            {
                switch (action)
                {
                    case "close":
                        await ToggleChat();
                        break;
                    case "show-messages":
                        ActiveTab = ChatPanelTab.Messages;
                        break;
                    case "show-attachments":
                        ActiveTab = ChatPanelTab.Attachments;
                        HasNewAttachment = false;
                        await RefreshChatAttachments();
                        break;
                    case "refresh-attachments":
                        await RefreshChatAttachments();
                        break;
                    case "delete-attachment":
                        var attachment = ChatAttachments.FirstOrDefault(x =>
                            string.Equals(x.Id, attachmentId, StringComparison.Ordinal));
                        if (attachment is not null)
                            await DeleteAttachment(attachment);
                        break;
                    case "send-message":
                        await OnSendButtonClick();
                        break;
                }

                StateHasChanged();
            });
        }

        public async Task DeleteAttachment(ChatAttachmentInfo attachment)
        {
            if (attachment is null || !attachment.CanDelete || !string.IsNullOrWhiteSpace(DeletingAttachmentId))
                return;

            DeletingAttachmentId = attachment.Id;
            AttachmentError = null;
            AttachmentSuccess = null;
            await InvokeAsync(StateHasChanged);

            try
            {
                var deleted = await MeetingService.DeleteChatAttachment(attachment.Id);
                if (!deleted)
                    throw new InvalidOperationException("The attachment could not be removed. It may already have been deleted.");

                AttachmentSuccess = $"{attachment.FileName} removed successfully.";
                await RefreshChatAttachments();
            }
            catch (Exception ex)
            {
                AppLog.Log($"Deleting chat attachment failed: {ex}");
                AttachmentError = ex.Message.Contains("only delete", StringComparison.OrdinalIgnoreCase)
                    ? "You can only remove files that you uploaded."
                    : "The attachment could not be removed. Please try again.";
            }
            finally
            {
                DeletingAttachmentId = null;
                await InvokeAsync(StateHasChanged);
            }
        }

        public async Task UploadAttachment(InputFileChangeEventArgs args)
        {
            // Recheck immediately before upload in case the meeting mode changed after
            // the attachment list was loaded.
            if (!CanUploadAttachments || !IsUploadAllowedByCurrentMode)
            {
                var message = "File uploads are not permitted for your role in the current chat mode.";
                AttachmentError = message;
                MeetingService.NotifyUser("Upload not permitted", message, true, "Files");
                await InvokeAsync(StateHasChanged);
                return;
            }

            if (IsUploadingAttachment) return;

            IReadOnlyList<IBrowserFile> files;
            try
            {
                // Blazor's default GetMultipleFiles() limit is 10. Use an explicit higher
                // ceiling so selections such as 13 files are not rejected before upload.
                files = args.GetMultipleFiles(MaxFilesPerSelection);
            }
            catch (InvalidOperationException ex)
            {
                AppLog.Log($"Chat attachment selection exceeded the per-selection limit: {ex.Message}");
                var message = $"You can select up to {MaxFilesPerSelection} files at once. Select fewer files and try again.";
                AttachmentError = message;
                MeetingService.NotifyUser("Too many files selected", message, true, "Files");
                await InvokeAsync(StateHasChanged);
                return;
            }

            if (files.Count == 0)
            {
                const string message = "Choose at least one file.";
                AttachmentError = message;
                MeetingService.NotifyUser("No files selected", message, true, "Files");
                await InvokeAsync(StateHasChanged);
                return;
            }

            IsUploadingAttachment = true;
            AttachmentError = null;
            AttachmentSuccess = null;
            await InvokeAsync(StateHasChanged);

            var uploadedFiles = new List<string>();
            var uploadErrors = new List<string>();

            try
            {
                // Keep uploads independent (25 MB per file), but allow a small number to
                // upload concurrently so multi-file batches are useful without flooding
                // the meeting server or exhausting browser/network resources.
                using var uploadGate = new SemaphoreSlim(3, 3);
                var results = await Task.WhenAll(files.Select(async file =>
                {
                    if (file.Size <= 0)
                        return (FileName: file.Name, Uploaded: false, Error: "choose a non-empty file.");

                    if (file.Size > MaxAttachmentBytes)
                        return (FileName: file.Name, Uploaded: false, Error: "the maximum attachment size is 25 MB.");

                    try
                    {
                        await uploadGate.WaitAsync();
                        try
                        {
                            await UploadAttachmentAsync(file);
                        }
                        finally
                        {
                            uploadGate.Release();
                        }

                        return (FileName: file.Name, Uploaded: true, Error: string.Empty);
                    }
                    catch (Exception ex)
                    {
                        AppLog.Log($"Chat attachment upload failed for {file.Name}: {ex}");
                        return (FileName: file.Name, Uploaded: false, Error: ex.Message);
                    }
                }));

                uploadedFiles.AddRange(results.Where(result => result.Uploaded).Select(result => result.FileName));
                uploadErrors.AddRange(results.Where(result => !result.Uploaded)
                    .Select(result => $"{result.FileName}: {result.Error}"));

                HasNewAttachment = false;
                if (uploadedFiles.Count > 0)
                    await RefreshChatAttachments();

                AttachmentSuccess = uploadedFiles.Count > 0
                    ? $"{uploadedFiles.Count} file(s) uploaded successfully."
                    : null;
                AttachmentError = uploadErrors.Count > 0 ? string.Join(" ", uploadErrors.Take(3)) : null;
                if (uploadErrors.Count > 3)
                    AttachmentError += $" {uploadErrors.Count - 3} more file(s) could not be uploaded.";

                if (uploadErrors.Count == 0)
                {
                    MeetingService.NotifyUser(
                        "Attachments uploaded",
                        $"{uploadedFiles.Count} file(s) uploaded successfully.",
                        false,
                        "Files");
                }
                else if (uploadedFiles.Count > 0)
                {
                    var firstErrors = string.Join(" ", uploadErrors.Take(2));
                    var remainingErrors = uploadErrors.Count > 2 ? $" {uploadErrors.Count - 2} additional file(s) failed." : string.Empty;
                    MeetingService.NotifyUser(
                        "Some attachments could not be uploaded",
                        $"Uploaded {uploadedFiles.Count} of {files.Count} file(s). {firstErrors}{remainingErrors}",
                        true,
                        "Files");
                }
                else
                {
                    var firstErrors = string.Join(" ", uploadErrors.Take(2));
                    var remainingErrors = uploadErrors.Count > 2 ? $" {uploadErrors.Count - 2} additional file(s) failed." : string.Empty;
                    MeetingService.NotifyUser(
                        "Attachment upload failed",
                        $"None of the {files.Count} selected file(s) could be uploaded. {firstErrors}{remainingErrors}",
                        true,
                        "Files");
                }
            }
            catch (Exception ex)
            {
                AppLog.Log($"Chat attachment batch upload failed: {ex}");
                const string message = "The selected files could not be uploaded. Check your connection and try again.";
                AttachmentError = message;
                MeetingService.NotifyUser("Attachment upload failed", message, true, "Files");
            }
            finally
            {
                IsUploadingAttachment = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        private async Task UploadAttachmentAsync(IBrowserFile file)
        {
            // Ticket issuance is performed over the existing SignalR connection. The server
            // derives the host identity from that live connection, not from form fields.
            var ticket = await MeetingService.CreateChatAttachmentUploadTicket(file.Name, file.Size);
            if (string.IsNullOrWhiteSpace(ticket.Ticket))
                throw new InvalidOperationException("The server did not authorize this upload.");

            if (string.IsNullOrWhiteSpace(MeetingService.BaseUrl))
                throw new InvalidOperationException("The meeting server URL is not configured.");

            var uploadUrl = MeetingService.BaseUrl.TrimEnd('/') + "/api/meetings/chat-attachments/upload";
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(ticket.Ticket), "ticket");
            await using var fileStream = file.OpenReadStream(MaxAttachmentBytes);
            using var fileContent = new StreamContent(fileStream, 81920);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType);
            form.Add(fileContent, "file", file.Name);

            using var request = new HttpRequestMessage(HttpMethod.Post, uploadUrl)
            {
                Content = form
            };
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                var responseText = await response.Content.ReadAsStringAsync();
                AppLog.Log($"Chat attachment upload returned {(int)response.StatusCode}: {responseText}");

                var serverMessage = string.Empty;
                try
                {
                    using var document = System.Text.Json.JsonDocument.Parse(responseText);
                    if (document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                        (document.RootElement.TryGetProperty("Message", out var messageElement) ||
                         document.RootElement.TryGetProperty("message", out messageElement)))
                    {
                        serverMessage = messageElement.GetString() ?? string.Empty;
                    }
                }
                catch (System.Text.Json.JsonException)
                {
                    // Keep the user-facing fallback when the server did not return JSON.
                }

                var friendlyMessage = response.StatusCode == System.Net.HttpStatusCode.Forbidden
                    ? "File attachments are no longer enabled for this chat mode."
                    : !string.IsNullOrWhiteSpace(serverMessage)
                        ? serverMessage
                        : "The file could not be uploaded. Please retry.";
                throw new InvalidOperationException(friendlyMessage);
            }
        }

        private string BuildAttachmentDownloadUrl(string ticket)
        {
            var baseUrl = MeetingService.BaseUrl.TrimEnd('/');
            return $"{baseUrl}/api/meetings/chat-attachments/download?ticket={Uri.EscapeDataString(ticket)}";
        }

        private static string FormatAttachmentSize(long sizeBytes)
        {
            if (sizeBytes < 1024) return $"{sizeBytes} B";
            if (sizeBytes < 1024 * 1024) return $"{sizeBytes / 1024d:0.#} KB";
            return $"{sizeBytes / (1024d * 1024d):0.##} MB";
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
            MeetingService.OnChatAttachmentsChanged -= OnChatAttachmentsChanged;
            MeetingService.OnChatAttachmentReceived -= OnChatAttachmentReceived;

            if (_chatJs is not null)
                _ = DisposeChatModuleAsync(_chatJs, _chatDotNet);
            else
                _chatDotNet?.Dispose();
        }

        private static async Task DisposeChatModuleAsync(
            IJSObjectReference module,
            DotNetObjectReference<ChatComponent>? dotNetReference)
        {
            try
            {
                await module.InvokeVoidAsync("disposeChatPanel");
            }
            catch
            {
                // The browser may already be navigating away or disconnected.
            }
            finally
            {
                dotNetReference?.Dispose();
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
}
