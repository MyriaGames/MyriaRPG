using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Systems.Enums;
using Myria.Wpf.Model;
using Myria.Wpf.Utils;
using Myria.Wpf.ViewModel;

namespace Myria.Wpf.ViewModel.Pages.Game.IngameWindow.Inventory
{
    /// <summary>
    /// ViewModel for the equipment panel (v0.3 revamp: every slot - weapons, armor pieces, six rings,
    /// the amulet and the three tools). Handles equip/unequip and drag-drop onto a slot.
    /// Subscribes to player.Inventory.ItemReceived so it stays in sync when
    /// InventoryGridViewModel makes changes to the shared player state.
    /// </summary>
    public class EquipmentViewModel : BaseViewModel
    {
        protected readonly Character _character;
        private string _equipmentTitle;
        private ItemTooltipViewModel _currentTooltip;
        private bool _isTooltipVisible;
        private string? _notificationMessage;
        private DispatcherTimer? _notificationTimer;

        [LocalizedKey("pg.inventory.equipment.title")]
        public string EquipmentTitle { get => _equipmentTitle; set => SetProperty(ref _equipmentTitle, value); }

        /// <summary>Every slot, in display order (EquipmentType.AllSlots).</summary>
        public ObservableCollection<EquipmentSlotViewModel> Slots { get; } = new();

        public ItemTooltipViewModel CurrentTooltip { get => _currentTooltip; set => SetProperty(ref _currentTooltip, value); }
        public bool IsTooltipVisible { get => _isTooltipVisible; set => SetProperty(ref _isTooltipVisible, value); }

        public string? NotificationMessage
        {
            get => _notificationMessage;
            private set
            {
                SetProperty(ref _notificationMessage, value);
                OnPropertyChanged(nameof(IsNotificationVisible));
            }
        }

        public bool IsNotificationVisible => _notificationMessage != null;

        public ICommand UnequipItemCommand { get; }
        public ICommand ShowTooltipCommand { get; }
        public ICommand HideTooltipCommand { get; }
        public ICommand DismissNotificationCommand { get; }

        public EquipmentViewModel(Character character)
        {
            _character = character ?? throw new ArgumentNullException(nameof(character));
            foreach (var slot in EquipmentType.AllSlots)
                Slots.Add(new EquipmentSlotViewModel(slot));
            _currentTooltip = new ItemTooltipViewModel();

            UnequipItemCommand = new RelayCommand<EquipmentSlotViewModel>(UnequipItem);
            ShowTooltipCommand = new RelayCommand<InventoryItemViewModel>(ShowTooltip);
            HideTooltipCommand = new RelayCommand(HideTooltip);
            DismissNotificationCommand = new RelayCommand(() => NotificationMessage = null);

            // Stay in sync with inventory changes triggered by InventoryGridViewModel
            _character.Inventory.ItemReceived += (s, e) => RefreshEquipmentSlots();
            _character.Inventory.ItemRemoved  += (s, e) => RefreshEquipmentSlots();

            RefreshEquipmentSlots();
        }

        protected override void OnLanguageChanged(object? sender, EventArgs e)
        {
            base.OnLanguageChanged(sender, e);
            foreach (var slot in Slots) slot.RefreshHint();
        }

        public void RefreshEquipmentSlots()
        {
            foreach (var slot in Slots)
                slot.Item = _character.InSlot(slot.SlotType)!;
        }

        /// <summary>An item dropped onto <paramref name="slotType"/> (a slot key): equipped there if it fits.</summary>
        public void HandleEquipmentDrop(InventoryItemViewModel draggedItem, string slotType)
        {
            if (draggedItem?.Item is not EquipmentItem equipment) return;
            if (!equipment.FitsClass(_character))
            {
                ShowNotification(Myria.Lib.Core.Systems.Localization.T("pg.inventory.wrong_class"));
                return;
            }
            if (!equipment.MeetsLevel(_character))
            {
                ShowNotification(Myria.Lib.Core.Systems.Localization.T("pg.inventory.level_too_low", equipment.RequiredLevel));
                return;
            }
            if (!EquipmentType.SlotsFor(equipment.SlotType, equipment.ToolType).Contains(slotType, StringComparer.OrdinalIgnoreCase))
            {
                ShowNotification(Myria.Lib.Core.Systems.Localization.T("pg.inventory.wrong_slot"));
                return;
            }
            ExecuteEquip(equipment, slotType);
        }

        protected virtual void ExecuteEquip(EquipmentItem equipment, string slotType)
        {
            if (!_character.Inventory.SwapEquipment(equipment, _character, slotType, out var reason) && reason != null)
                ShowNotification(reason);
            RefreshEquipmentSlots();
        }

        private void UnequipItem(EquipmentSlotViewModel slot)
        {
            if (slot?.Item == null) return;
            ExecuteUnequip(slot.Item, slot.SlotType);
        }

        protected virtual void ExecuteUnequip(EquipmentItem item, string slotType)
        {
            // Delegates to Inventory.UnequipSlot — the same method the multiplayer server
            // calls (GameHub.UnequipItem).
            _character.Inventory.UnequipSlot(slotType, _character);
            RefreshEquipmentSlots();
        }

        private void ShowTooltip(InventoryItemViewModel itemViewModel)
        {
            if (itemViewModel?.Item == null) return;
            CurrentTooltip.SetItem(itemViewModel.Item, _character);
            IsTooltipVisible = true;
        }

        private void HideTooltip() => IsTooltipVisible = false;

        protected void ShowNotification(string message)
        {
            NotificationMessage = message;
            _notificationTimer?.Stop();
            _notificationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _notificationTimer.Tick += (s, e) =>
            {
                NotificationMessage = null;
                _notificationTimer?.Stop();
            };
            _notificationTimer.Start();
        }
    }

    /// <summary>
    /// ViewModel for a single equipment slot (a slot key from EquipmentType.AllSlots).
    /// </summary>
    public class EquipmentSlotViewModel : BaseViewModel
    {
        private string _slotType;
        private EquipmentItem _item;
        private Brush _borderColor;
        private string _hint = "";

        /// <summary>The slot key (Weapon, OffHand, ..., Ring1-Ring6, Accessory, Tool:Ore, ...).</summary>
        public string SlotType { get => _slotType; set => SetProperty(ref _slotType, value); }
        public EquipmentItem Item { get => _item; set => SetProperty(ref _item, value); }
        public Brush BorderColor { get => _borderColor; set => SetProperty(ref _borderColor, value); }
        /// <summary>The empty slot's label.</summary>
        public string Hint { get => _hint; set => SetProperty(ref _hint, value); }

        public EquipmentSlotViewModel(string slotType)
        {
            _slotType = slotType;
            string type = EquipmentType.ItemTypeOfSlot(slotType);
            BorderColor = type switch
            {
                EquipmentType.Weapon or EquipmentType.OffHand => new SolidColorBrush(Color.FromRgb(255, 183, 0)),
                EquipmentType.Ring or EquipmentType.Accessory => new SolidColorBrush(Color.FromRgb(0, 112, 221)),
                EquipmentType.Tool                           => new SolidColorBrush(Color.FromRgb(160, 120, 80)),
                _                                            => new SolidColorBrush(Color.FromRgb(30, 255, 0)),
            };
            RefreshHint();
        }

        public void RefreshHint()
        {
            string type = EquipmentType.ItemTypeOfSlot(_slotType);
            string key = type switch
            {
                EquipmentType.Tool => "pg.inventory.slot.tool." + _slotType[(_slotType.IndexOf(':') + 1)..].ToLowerInvariant(),
                _ => "pg.inventory.slot." + type.ToLowerInvariant(),
            };
            Hint = Myria.Lib.Core.Systems.Localization.T(key);
        }
    }
}
