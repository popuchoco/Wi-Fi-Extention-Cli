internal sealed record DeviceProfile(
    string Id,
    string DisplayName,
    string DefaultUsername,
    string DefaultPassword,
    string[] DocumentedUrls,
    string[] DocumentedModes,
    string ModeNote);
