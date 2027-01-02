namespace F1Controller.UI;

/// <summary>F1 2021 track ids as short names, and the order the game lists its circuits in.</summary>
public static class TrackNames
{
    private static readonly string[] Names =
    [
        "Melbourne", "Paul Ricard", "Shanghai", "Bahrain", "Catalunya", "Monaco", "Montreal",
        "Silverstone", "Hockenheim", "Hungaroring", "Spa", "Monza", "Singapore", "Suzuka",
        "Abu Dhabi", "Austin", "Interlagos", "Austria", "Sochi", "Mexico", "Baku",
        "Bahrain Short", "Silverstone Short", "Austin Short", "Suzuka Short", "Hanoi",
        "Zandvoort", "Imola", "Portimao", "Jeddah",
    ];

    private static readonly int[] GameOrder = [3, 27, 28, 4, 5, 20, 6, 1, 17, 7, 9, 10, 26, 11, 18, 12, 13, 15, 19, 16, 0, 29, 14, 2];

    public static string Short(int id) => id < 0 ? "Unknown track" : id < Names.Length ? Names[id] : $"Track {id}";

    public static int Order(int id)
    {
        int at = Array.IndexOf(GameOrder, id);
        return at < 0 ? GameOrder.Length + id : at;
    }
}
