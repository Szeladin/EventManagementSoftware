namespace UbbEvents.Web.Formatting;

public static class PlaceText
{
    public static string Of(string name, string? buildingName) => buildingName is null ? name : $"{buildingName}, {name}";
}