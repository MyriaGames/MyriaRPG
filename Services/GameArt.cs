using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Builder;
using Myria.Lib.Core.Systems.Enums;

namespace Myria.Wpf.Services
{
    /// <summary>
    /// The painted art (v0.3, 2026-11-29; sources and licenses in CREDITS.md): item icons
    /// picked by what an item is, one icon per skill, and monster portraits for the fight HUD. Everything
    /// without art returns null, so callers keep their old vector icon or glyph.
    /// </summary>
    public static class GameArt
    {
        private const string Root = "pack://application:,,,/Data/images/";
        private static readonly ConcurrentDictionary<string, ImageSource?> Images = new();
        private static readonly ConcurrentDictionary<string, string?> ItemIconNames = new();
        private static readonly ConcurrentDictionary<string, DataTemplate> Templates = new();
        private static readonly Regex MonsterKey = new(@"monster\.[a-z0-9_]+\.name", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Monster ids with a portrait (Data/images/portraits/monsters/{id}.jpg).</summary>
        private static readonly int[] PortraitIds = { 1, 2, 3, 4, 5, 7, 10, 11, 16, 18, 20, 21, 22, 23, 24, 32, 39, 45, 55 };
        private static Dictionary<string, int>? _portraitByKey;

        private static ImageSource? Load(string relative) => Images.GetOrAdd(relative, rel =>
        {
            try
            {
                var uri = new Uri(Root + rel, UriKind.Absolute);
                if (Application.GetResourceStream(uri) is null) return null;
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = uri;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch { return null; }   // no such resource (or no WPF application, e.g. in tests)
        });

        // ── Items ───────────────────────────────────────────────────────────────

        /// <summary>The painted icon of item <paramref name="itemId"/>, or null (keep the vector icon).</summary>
        public static ImageSource? ItemIcon(string? itemId) =>
            ItemIconName(itemId) is { } name ? Load($"icons/items/{name}.png") : null;

        /// <summary>A DataTemplate showing <see cref="ItemIcon"/>, or null.</summary>
        public static DataTemplate? ItemIconTemplate(string? itemId)
        {
            if (ItemIconName(itemId) is not { } name || ItemIcon(itemId) is not { } source) return null;
            return Templates.GetOrAdd(name, _ =>
            {
                var image = new FrameworkElementFactory(typeof(Image));
                image.SetValue(Image.SourceProperty, source);
                image.SetValue(Image.StretchProperty, Stretch.Uniform);
                image.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
                var template = new DataTemplate { VisualTree = image };
                template.Seal();
                return template;
            });
        }

        private static string? ItemIconName(string? itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId)) return null;
            return ItemIconNames.GetOrAdd(itemId, id =>
            {
                Item? item;
                try { item = ItemFactory.CreateItem(id); } catch { return null; }
                return item switch
                {
                    EquipmentItem e => GearIcon(e),
                    ConsumableItem c when (c.ManaRestore > 0 || c.ManaPercent > 0) && c.HealAmount <= 0 && c.HealPercent <= 0 => "potionblue",
                    ConsumableItem c when c.HealAmount > 0 || c.HealPercent > 0 => "potionred",
                    InventoryExpansion => "bag",
                    _ => null,
                };
            });
        }

        private static string? GearIcon(EquipmentItem e)
        {
            var cls = e.AllowedClasses;
            bool Has(string c) => cls.Contains(c, StringComparer.OrdinalIgnoreCase);
            bool plate = Has("Barbarian") || (Has("Guardian") && !Has("Cleric"));
            bool leather = !plate && (Has("Rogue") || Has("Archer") || Has("Hunter")) && !Has("Cleric");
            // Weapons and off-hands by their kind (v0.3 class rework); hammers, lances and spears use the
            // sword icon until they get their own.
            string? weapon = e.WeaponType switch
            {
                WeaponType.Bow or WeaponType.Crossbow or WeaponType.Slingshot => "crossbow",
                WeaponType.Axe or WeaponType.Greataxe => "axe",
                WeaponType.Dagger or WeaponType.Katana => "swordblood",
                WeaponType.Sword or WeaponType.Greatsword or WeaponType.Hammer or WeaponType.Lance or WeaponType.Spear => "sword",
                WeaponType.Soulblade => "sword",
                WeaponType.Shield => "shield",
                WeaponType.Tome => "bookholy",
                _ => null,   // staves and wands: no painted icon yet
            };
            return e.SlotType switch
            {
                EquipmentType.Weapon or EquipmentType.OffHand => weapon,
                EquipmentType.Helmet => "helmet",
                EquipmentType.Armor when plate => "armor",
                EquipmentType.Armor when leather => "armorgold",
                EquipmentType.Gloves => "glove",
                EquipmentType.Pants => "legarmor",
                EquipmentType.Boots => "boots",
                EquipmentType.Ring => "ringmagic",
                _ => null,   // staves, scepters, orbs, robes, amulets, tools: no painted icon yet
            };
        }

        // ── Skills ──────────────────────────────────────────────────────────────

        /// <summary>The icon of skill <paramref name="skillId"/>, or null.</summary>
        public static ImageSource? SkillIcon(string? skillId) =>
            string.IsNullOrWhiteSpace(skillId) ? null : Load($"icons/skills/{skillId}.png");

        // ── Monsters ────────────────────────────────────────────────────────────

        /// <summary>The portrait of the monster named <paramref name="nameOrKey"/> (its name key, as fights
        /// carry it - "monster.goblin.name", possibly with a suffix), or null.</summary>
        public static ImageSource? MonsterPortrait(string? nameOrKey)
        {
            if (string.IsNullOrWhiteSpace(nameOrKey)) return null;
            _portraitByKey ??= PortraitIds
                .Select(id => (id, key: MonsterService.GetMonsterById(id)?.Name))
                .Where(x => x.key is not null)
                .GroupBy(x => x.key!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().id, StringComparer.OrdinalIgnoreCase);
            var key = MonsterKey.Match(nameOrKey) is { Success: true } m ? m.Value : nameOrKey.Trim();
            return _portraitByKey.TryGetValue(key, out int monsterId) ? Load($"portraits/monsters/{monsterId}.jpg") : null;
        }
    }
}
