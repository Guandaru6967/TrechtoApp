namespace TrechtoStreamSDK.Hubs;

public partial class MeetingHub
{
    /// <summary>
    /// Keeps display names distinct inside a meeting without changing the persistent user
    /// ID or any mediasoup/participant keys. This also disambiguates older anonymous
    /// accounts whose display names were generated from only a few caller-ID characters.
    /// </summary>
    private string EnsureUniqueMeetingDisplayName(string meetingId, string participantId, string proposedName)
    {
        var baseName = string.IsNullOrWhiteSpace(proposedName) ? "Participant" : proposedName.Trim();
        var existingNames = ConnectionService.ConnectionCollection
            .Where(x => x.MeetingId == meetingId && x.ParticipantId != participantId)
            .Select(x => x.UserName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Older anonymous names were generated from a short caller-ID prefix (for
        // example, USR-990). Add a stable suffix for every such label, not only after
        // noticing another participant, so simultaneous joins cannot receive the same
        // display name. The underlying participant/user ID is never changed.
        var candidate = baseName;
        if (baseName.StartsWith("USR-", StringComparison.OrdinalIgnoreCase) && baseName.Length <= 12)
        {
            var normalizedId = new string((participantId ?? string.Empty)
                .Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            var suffix = normalizedId.Length >= 10
                ? normalizedId[^10..]
                : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(participantId ?? string.Empty)))[..10];
            candidate = $"{baseName} ({suffix})";
       }
        else if (!existingNames.Contains(baseName))
        {
            return baseName;
       }

        if (!existingNames.Contains(candidate))
            return candidate;

        var stableId = new string((participantId ?? string.Empty)
            .Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        var fallback = stableId.Length >= 16 ? stableId[^16..] :
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(participantId ?? string.Empty)))[..16];
        candidate = $"{baseName} ({fallback})";
        var counter = 2;
        while (existingNames.Contains(candidate))
        {
            candidate = $"{baseName} ({fallback}-{counter})";
            counter++;
       }

        return candidate;
   }

}
