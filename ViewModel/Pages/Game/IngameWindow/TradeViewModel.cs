using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Builder;
using Myria.Wpf.Model;
using Myria.Wpf.Services;
using Myria.Wpf.Utils;
using Myria.Wpf.View.Windows;
using Myria.Wpf.ViewModel.Pages.Game.IngameWindow.Inventory;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Loc = Myria.Lib.Core.Systems.Localization;

namespace Myria.Wpf.ViewModel.Pages.Game.IngameWindow
{
    public class TradeItemVm : BaseViewModel
    {
        public string ItemId   { get; init; } = "";
        public string Name     { get; init; } = "";
        public int    Quantity { get; init; }
        public int    UpgradeLevel { get; init; }
        public float  CraftQuality { get; init; } = 1f;
    }

    public class TradeViewModel : BaseViewModel
    {
        public string PartnerName       { get; private set; } = "";
        public string Title             => Loc.T("pg.trade.title");
        public string HeaderText        => Loc.T("pg.trade.header", PartnerName);
        public string MyOfferLabel      => Loc.T("pg.trade.my_offer");
        public string PartnerOfferLabel => Loc.T("pg.trade.partner_offer", PartnerName);
        public string MyGoldText        => Loc.T("pg.trade.gold_bronze", MyGold);
        public string TheirGoldText     => Loc.T("pg.trade.gold_bronze", TheirGold);
        public string ImReadyText       => Loc.T("pg.trade.ready.self");
        public string PartnerReadyText  => Loc.T("pg.trade.ready.partner");
        public string PartnerNotReadyText => Loc.T("pg.trade.ready.partner_not");
        public string GoldOfferLabel    => Loc.T("pg.trade.gold_offer");
        public string SetLabel          => Loc.T("pg.trade.set");
        public string CancelTradeLabel  => Loc.T("pg.trade.cancel");

        public ObservableCollection<TradeItemVm> MyItems    { get; } = new();
        public ObservableCollection<TradeItemVm> TheirItems { get; } = new();

        private long _myGold;
        public long MyGold
        {
            get => _myGold;
            set { _myGold = value; OnPropertyChanged(); OnPropertyChanged(nameof(MyGoldText)); }
        }

        private long _theirGold;
        public long TheirGold
        {
            get => _theirGold;
            set { _theirGold = value; OnPropertyChanged(); OnPropertyChanged(nameof(TheirGoldText)); }
        }

        private bool _imReady;
        public bool ImReady
        {
            get => _imReady;
            set
            {
                _imReady = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ConfirmLabel));
                (ConfirmCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }

        private bool _theyAreReady;
        public bool TheyAreReady
        {
            get => _theyAreReady;
            set { _theyAreReady = value; OnPropertyChanged(); OnPropertyChanged(nameof(TheirReadyText)); }
        }

        public string ConfirmLabel  => ImReady ? Loc.T("pg.trade.waiting") : Loc.T("pg.trade.confirm");
        public string TheirReadyText => TheyAreReady ? Loc.T("pg.trade.ready") : Loc.T("pg.trade.not_ready");

        private string _goldInput = "0";
        public string GoldInput
        {
            get => _goldInput;
            set { _goldInput = value; OnPropertyChanged(); }
        }

        private string? _resultMessage;
        public string? ResultMessage
        {
            get => _resultMessage;
            private set { SetProperty(ref _resultMessage, value); OnPropertyChanged(nameof(IsResultVisible)); }
        }

        public bool IsResultVisible => _resultMessage != null;

        private DispatcherTimer? _resultTimer;

        public ICommand ConfirmCommand      { get; }
        public ICommand CancelCommand       { get; }
        public ICommand SetGoldCommand      { get; }
        public ICommand RemoveItemCommand   { get; }
        public ICommand DismissResultCommand { get; }

        public InventoryGridViewModel InventoryGrid { get; }

        // Called by ViewModel_PageGame when TradeStarted event fires.
        public static TradeViewModel? Current { get; private set; }

        public TradeViewModel(string partnerName)
        {
            PartnerName  = partnerName;
            Current      = this;
            InventoryGrid = new InventoryGridViewModel(UserAccountService.CurrentCharacter);

            ConfirmCommand    = new RelayCommand(Confirm, () => !ImReady);
            CancelCommand     = new RelayCommand(Cancel);
            SetGoldCommand    = new RelayCommand(SetGold);
            RemoveItemCommand = new RelayCommand<TradeItemVm>(item =>
            {
                if (item is not null)
                    _ = GameHubService.RemoveTradeItemInstanceAsync(item.ItemId, item.UpgradeLevel, item.CraftQuality);
            });
            DismissResultCommand = new RelayCommand(() => ResultMessage = null);

            GameHubService.TradeUpdated   += OnUpdated;
            GameHubService.TradeCompleted += OnCompleted;
            GameHubService.TradeCancelled += OnCancelled;

            // Unsubscribe was previously only reachable via OnCompleted/OnCancelled - both
            // server-pushed events that can never arrive if the connection drops mid-trade, so a
            // disconnect (or a SignalR auto-reconnect, which gets a new connection id server-side
            // and so orphans this trade's server-side session just the same as a real drop) left
            // this instance's subscriptions and its static Current reference alive forever. Any
            // GameHubService.HubConnected firing after this instance already exists is always a
            // genuine reconnect (the very first connect necessarily happened before any trade
            // could have started) - reusing OnCancelled's existing generic-reason path closes the
            // window and unsubscribes exactly like a server-cancelled trade would.
            GameHubService.HubConnected += OnHubReconnectedWhileTrading;
        }

        protected override void OnLanguageChanged(object? sender, EventArgs e)
        {
            base.OnLanguageChanged(sender, e);
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(HeaderText));
            OnPropertyChanged(nameof(MyOfferLabel));
            OnPropertyChanged(nameof(PartnerOfferLabel));
            OnPropertyChanged(nameof(MyGoldText));
            OnPropertyChanged(nameof(TheirGoldText));
            OnPropertyChanged(nameof(ImReadyText));
            OnPropertyChanged(nameof(PartnerReadyText));
            OnPropertyChanged(nameof(PartnerNotReadyText));
            OnPropertyChanged(nameof(GoldOfferLabel));
            OnPropertyChanged(nameof(SetLabel));
            OnPropertyChanged(nameof(ConfirmLabel));
            OnPropertyChanged(nameof(TheirReadyText));
            OnPropertyChanged(nameof(CancelTradeLabel));
        }

        public void Unsubscribe()
        {
            GameHubService.TradeUpdated   -= OnUpdated;
            GameHubService.TradeCompleted -= OnCompleted;
            GameHubService.TradeCancelled -= OnCancelled;
            GameHubService.HubConnected   -= OnHubReconnectedWhileTrading;
            if (Current == this) Current = null;
        }

        private void OnHubReconnectedWhileTrading() => OnCancelled("connection_lost");

        private void OnUpdated(TradeSnapshot snap)
        {
            MyItems.Clear();
            TheirItems.Clear();
            foreach (var i in snap.MyItems)  MyItems.Add(ToVm(i));
            foreach (var i in snap.TheirItems) TheirItems.Add(ToVm(i));
            MyGold        = snap.MyGold;
            TheirGold     = snap.TheirGold;
            ImReady       = snap.ImReady;
            TheyAreReady  = snap.TheyAreReady;
        }

        // Inventory and gold were already updated by the server push (CharacterUpdated) that
        // precedes TradeCompleted - nothing to mirror here.
        private void OnCompleted()
        {
            Unsubscribe();
            Application.Current.Dispatcher.Invoke(() => ShowResult(Loc.T("pg.trade.completed"), closeWindow: true));
        }

        // Shows the outcome (completion or cancellation) inline in the trade window
        // instead of a native MessageBox, then auto-closes shortly after.
        private void ShowResult(string message, bool closeWindow)
        {
            ResultMessage = message;
            _resultTimer?.Stop();
            _resultTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _resultTimer.Tick += (s, e) =>
            {
                _resultTimer?.Stop();
                ResultMessage = null;
                if (closeWindow)
                    MainWindow.Instance.tradeWindow.Visibility = Visibility.Hidden;
            };
            _resultTimer.Start();
        }

        private void OnCancelled(string reason)
        {
            Unsubscribe();
            string msg = reason switch
            {
                "partner_offline"    => Loc.T("pg.trade.cancelled.partner_offline"),
                "item_not_available" => Loc.T("pg.trade.cancelled.item_not_available"),
                "gold_not_available" => Loc.T("pg.trade.cancelled.gold_not_available"),
                _                    => Loc.T("pg.trade.cancelled")
            };
            Application.Current.Dispatcher.Invoke(() => ShowResult(msg, closeWindow: true));
        }

        // The upgrade level is part of what's offered: a +7 sword shows as such on both sides.
        private static TradeItemVm ToVm(TradeItem i) => new()
        {
            ItemId = i.ItemId,
            Name = i.UpgradeLevel > 0 ? $"{i.Name} +{i.UpgradeLevel}" : i.Name,
            Quantity = i.Quantity,
            UpgradeLevel = i.UpgradeLevel,
            CraftQuality = i.CraftQuality
        };

        public void AddItemByDrop(InventoryItemViewModel item)
        {
            if (item?.Item is Myria.Lib.Core.Entities.Items.EquipmentItem eq)
                _ = GameHubService.AddTradeItemInstanceAsync(eq.Id, 1, eq.UpgradeLevel, eq.CraftQuality);
            else if (item?.Item != null)
                _ = GameHubService.AddTradeItemAsync(item.Item.Id, 1);
        }

        // Set optimistically so the button disables immediately — if both players are
        // already ready, the server jumps straight to TradeCompleted with no snapshot in
        // between, so waiting for a server round-trip would leave a window where Confirm
        // (or another action) could still be pressed while the trade is being finalized.
        private void Confirm()
        {
            ImReady = true;
            _ = GameHubService.ConfirmTradeAsync();
        }
        private void Cancel()  => _ = GameHubService.CancelTradeAsync();

        private void SetGold()
        {
            if (long.TryParse(GoldInput, out long amount))
                _ = GameHubService.SetTradeGoldAsync(amount);
        }
    }
}
