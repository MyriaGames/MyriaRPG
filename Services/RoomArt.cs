using System.Collections.Concurrent;
using System.Windows;

namespace Myria.Wpf.Services
{
    /// <summary>
    /// Which picture a room shows (v0.3, 2026-11-29). A room's own image wins
    /// (<c>Data/images/rooms/{room name}.jpg</c>, e.g. room.xarra.market.jpg) - so per-room art from the
    /// artist works without code changes. Until then a room shows the picture of its kind of place: the
    /// map below, by room name or by the room name's area prefix (room.xarra.* -> a city street), then a
    /// default. These pictures are placeholders until the commissioned art arrives.
    /// </summary>
    public static class RoomArt
    {
        private const string Folder = "/Data/images/rooms/";
        private const string Default = "room.cera.valley";
        private static readonly ConcurrentDictionary<string, bool> Exists = new();

        // Placeholder pictures by place. Keys are room names or area prefixes (the room name without its
        // last part); values are image names in Data/images/rooms (without .jpg).
        private static readonly Dictionary<string, string> Places = new(StringComparer.OrdinalIgnoreCase)
        {
            // Xarra (the big city; the old "Elorium" pictures)
            ["room.xarra"]               = "room.elorium.east.district",
            ["room.xarra.center"]        = "room.elorium.center",
            ["room.xarra.palace"]        = "room.elorium.center",
            ["room.xarra.market"]        = "room.elorium.center.market",
            ["room.xarra.cathedral"]     = "room.elorium.center.cathedral",
            ["room.xarra.academy"]       = "room.elorium.center.spellbound",
            ["room.xarra.spellbound"]    = "room.elorium.center.spellbound",
            ["room.xarra.smithy"]        = "room.elorium.north.smithy",
            ["room.xarra.manufactory"]   = "room.elorium.north.smithy",
            ["room.xarra.north"]         = "room.elorium.north.district",
            ["room.xarra.south"]         = "room.elorium.south.district",
            ["room.xarra.west_gate"]     = "room.elorium.north.gate",
            ["room.xarra.eastern_gate"]  = "room.elorium.east.gate",
            // Hydea (the old "Lumina" pictures)
            ["room.hydea"]               = "room.lumina.center",
            ["room.hydea.east"]          = "room.lumina.east",
            ["room.hydea.west"]          = "room.lumina.east",
            ["room.hydea.north"]         = "room.lumina.north",
            ["room.hydea.south"]         = "room.lumina.north",
            ["room.hydea.mines"]         = "room.elorium.north.smithy",
            ["room.hydea.arena"]         = "room.ceralith.east",
            // towns and villages
            ["room.gerlyas"]             = "room.ceralith.outskirts",
            ["room.village.selvra"]      = "room.cera.farmland",
            ["room.village.tornhal"]     = "room.ceralith.outskirts",
            ["room.village.kharvel"]     = "room.cera.hill",
            ["room.village"]             = "room.cera.farmland",
            // valley trails
            ["room.novmito"]             = "room.cera.valley",
            ["room.novmito.3"]           = "room.cera.hill",
            ["room.novmito.turn"]        = "room.cera.river",
            ["room.novmito.4"]           = "room.cera.hill",
            ["room.novmito.5"]           = "room.cera.hill",
            ["room.grelmito"]            = "room.cera.valley",
            ["room.grelmito.2"]          = "room.cera.hill",
            ["room.grelmito.3"]          = "room.elor.plateau",
            ["room.grelmito.5"]          = "room.whisperingwoods.edge",
            // Whispering Woods
            ["room.whispering_woods"]    = "room.whisperingwoods.hollow",
            ["room.whispering_woods.1"]  = "room.whisperingwoods.edge",
            ["room.whispering_woods.5"]  = "room.whisperingwoods.edge",
            ["room.whispering_woods.6"]  = "room.whisperingwoods.lumina",
            ["room.whispering_woods.7"]  = "room.whisperingwoods.edge",
            // Hydea mine (the old "Lumina caves")
            ["room.cave"]                = "room.luminacaves.chamber.echoes",
            ["room.cave.entrance"]       = "room.luminacaves.start",
            ["room.cave.dark_passage"]   = "room.luminacaves.passage.dark",
            ["room.cave.abyss_passage"]  = "room.luminacaves.passage.dark",
            ["room.cave.chamber_ancient"] = "room.luminacaves.chamber.hollowcrypt",
            ["room.cave.chamber_hollow"] = "room.luminacaves.chamber.hollowcrypt",
            // Plateau Pass: foothills, then the high road
            ["room.mountain_pass"]       = "room.elor.plateau",
            ["room.mountain_pass.1"]     = "room.sunstone.pass",
            ["room.mountain_pass.2"]     = "room.sunstone.pass",
            ["room.mountain_pass.3"]     = "room.sunstone.pass",
            ["room.mountain_pass.4"]     = "room.sunstone.pass",
            ["room.mountain_pass.5"]     = "room.sunstone.pass",
            // dungeons
            ["room.hollow_crypt"]        = "room.luminacaves.chamber.hollowcrypt",
            ["room.hollow_crypt.1"]      = "room.luminacaves.passage.dark",
            ["room.sunken_grotto"]       = "room.luminacaves.chamber.echoes",
            ["room.sunken_grotto.1"]     = "room.luminacaves.start",
            ["room.rootdeep_barrow"]     = "room.whisperingwoods.hollow",
            ["room.ashen_aerie"]         = "place.ashen_aerie",
        };

        /// <summary>The pack path of the picture room <paramref name="roomName"/> shows.</summary>
        public static string ImageFor(string? roomName) => Folder + ImageNameFor(roomName) + ".jpg";

        /// <summary>The picture's name (without folder and .jpg).</summary>
        public static string ImageNameFor(string? roomName)
        {
            if (string.IsNullOrWhiteSpace(roomName)) return Default;
            if (HasImage(roomName)) return roomName;   // the room's own picture
            for (string key = roomName; ; )
            {
                if (Places.TryGetValue(key, out var place)) return place;
                int dot = key.LastIndexOf('.');
                if (dot <= "room".Length) break;
                key = key[..dot];
            }
            return Default;
        }

        /// <summary>Every place picture the map uses (for tests).</summary>
        public static IEnumerable<string> PlacePictures => Places.Values.Distinct().Append(Default);

        private static bool HasImage(string name) => Exists.GetOrAdd(name, n =>
        {
            try { return Application.GetResourceStream(new Uri($"pack://application:,,,{Folder}{n}.jpg")) is not null; }
            catch { return false; }   // no such resource (or no WPF application, e.g. in tests)
        });
    }
}
