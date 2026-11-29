using System.Collections;
using System.IO;
using System.Resources;
using System.Text.Json;
using Myria.Wpf.Services;
using Xunit;

namespace Myria.Wpf.Tests;

/// <summary>
/// Room pictures (v0.3, 2026-11-29): until the commissioned art arrives every room shows the picture of
/// its kind of place; a picture named after the room wins. These check every room ends up on a picture
/// that is really in the app.
/// </summary>
public class RoomArtTests
{
    private static HashSet<string> RoomPictures()
    {
        var asm = typeof(RoomArt).Assembly;
        using var stream = asm.GetManifestResourceStream(asm.GetName().Name + ".g.resources")!;
        using var reader = new ResourceReader(stream);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry e in reader)
            if (e.Key is string k && k.StartsWith("data/images/rooms/") && k.EndsWith(".jpg"))
                names.Add(k["data/images/rooms/".Length..^".jpg".Length]);
        return names;
    }

    /// <summary>The room names from the game data (the repo's Lib), found from the test's folder.</summary>
    private static List<string> RoomNames()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Myria.Lib", "Myria.Lib.Core", "Data", "common", "rooms.json");
            if (!File.Exists(path)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.EnumerateArray().Select(r => r.GetProperty("Name").GetString()!).ToList();
        }
        throw new FileNotFoundException("rooms.json not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void EveryPlacePicture_IsInTheApp()
    {
        var pictures = RoomPictures();
        Assert.All(RoomArt.PlacePictures, p => Assert.Contains(p, pictures));
    }

    [Fact]
    public void EveryRoom_ShowsAPicture_ThatIsInTheApp()
    {
        var pictures = RoomPictures();
        var rooms = RoomNames();
        Assert.True(rooms.Count >= 100);
        Assert.All(rooms, r => Assert.Contains(RoomArt.ImageNameFor(r), pictures));
    }

    [Theory]
    [InlineData("room.xarra.market", "room.elorium.center.market")]
    [InlineData("room.xarra.east", "room.elorium.east.district")]          // by its area
    [InlineData("room.cave.entrance", "room.luminacaves.start")]
    [InlineData("room.ashen_aerie.4", "place.ashen_aerie")]
    [InlineData("room.mountain_pass.2", "room.sunstone.pass")]
    [InlineData("room.mountain_pass.9", "room.elor.plateau")]
    [InlineData("room.nowhere.1", "room.cera.valley")]                    // the default
    public void Rooms_ShowTheirPlacesPicture(string room, string picture)
    {
        Assert.Equal(picture, RoomArt.ImageNameFor(room));
    }
}
