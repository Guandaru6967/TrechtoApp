let chatRoot = null;
let chatDotNet = null;
let chatClickHandler = null;
let chatKeyHandler = null;

export function initializeChatPanel(root, dotNetReference) {
    if (!root || !dotNetReference) return;

    if (chatRoot === root && chatDotNet === dotNetReference && chatClickHandler) {
        return;
    }

    disposeChatPanel();
    chatRoot = root;
    chatDotNet = dotNetReference;

    chatClickHandler = (event) => {
        const origin = event.target instanceof Element ? event.target : null;
        const control = origin?.closest?.("[data-chat-action]");
        if (!control || !chatRoot?.contains(control) || control.disabled) return;

        const action = control.getAttribute("data-chat-action");
        const attachmentId = control.getAttribute("data-attachment-id");
        if (!action) return;

        event.preventDefault();
        invokeChatAction(action, attachmentId);
    };

    chatKeyHandler = (event) => {
        const target = event.target;
        if (!(target instanceof HTMLInputElement) ||
            !target.matches(".trechto-chat__message-input") ||
            event.key !== "Enter" || event.isComposing || target.readOnly) {
            return;
        }

        event.preventDefault();
        invokeChatAction("send-message", null);
    };

    root.addEventListener("click", chatClickHandler);
    root.addEventListener("keydown", chatKeyHandler);
}

function invokeChatAction(action, attachmentId) {
    if (!chatDotNet) return;
    chatDotNet.invokeMethodAsync("HandleChatPanelAction", action, attachmentId ?? null)
        .catch(error => console.warn(`[Trechto chat] Action '${action}' failed:`, error));
}

export function disposeChatPanel() {
    if (chatRoot && chatClickHandler) {
        chatRoot.removeEventListener("click", chatClickHandler);
    }
    if (chatRoot && chatKeyHandler) {
        chatRoot.removeEventListener("keydown", chatKeyHandler);
    }

    chatRoot = null;
    chatDotNet = null;
    chatClickHandler = null;
    chatKeyHandler = null;
}

export function readMessageInput(input) {
    if (!(input instanceof HTMLInputElement)) {
        return null;
    }

    return input.value;
}

export function clearMessageInput(input) {
    if (!(input instanceof HTMLInputElement)) {
        return;
    }

    input.value = '';
    input.focus();
}
