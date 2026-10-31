export function readMessageInput(input) {
    // The Razor @ref is passed in from this ChatComponent instance, so this does not
    // depend on a global selector or accidentally read another chat input.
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
