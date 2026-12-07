namespace UbbEvents.Domain.Images;

public enum ImageOwner
{
    Offer = 0,
    Edition = 1,
    MainEvent = 2,
    Path = 3,
}

[Flags]
public enum ImageSizes
{
    None = 0,
    Small = 1,
    Medium = 2,
    Large = 4,
}

public enum ImageStatus
{
    Uploaded = 0,
    Attached = 1,
    Removed = 2,
}