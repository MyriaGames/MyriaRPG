namespace Myria.Wpf.Model
{
    // UpgradeLevel/CraftQuality: which equipment piece is offered (0 / 1 for anything else).
    public record TradeItem(string ItemId, string Name, int Quantity, int UpgradeLevel = 0, float CraftQuality = 1f);

    public record TradeSnapshot(
        List<TradeItem> MyItems,
        List<TradeItem> TheirItems,
        long MyGold,
        long TheirGold,
        bool ImReady,
        bool TheyAreReady);
}
