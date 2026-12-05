using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Builder;
using Myria.Lib.Core.Services.Manager;
using Myria.Lib.Core.Systems;
using Myria.Lib.Core.Systems.Enums;
using Myria.Wpf.Services;
using Myria.Wpf.Utils;
using Myria.Wpf.View.Pages.Game;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Myria.Wpf.ViewModel.Pages
{
    /// <summary>
    /// Shown instead of Page_Game when a character's class no longer exists (v0.3 class rework: Elemental,
    /// Arcane and Runic Mage were removed - see ClassMigration).
    /// Mirrors ViewModel_RaceSelectionPage's "must resolve before entering the game" pattern.
    /// </summary>
    public class ViewModel_ClassReselectionPage : BaseViewModel
    {
        private readonly Character _character;

        public string Title      => Localization.T("pg.class_reselect.title");
        public string Subtitle   => Localization.T("pg.class_reselect.subtitle", Localization.T($"class.{_character.Class}"));
        public string BtnBack    => Localization.T("app.general.UI.back");
        public string BtnConfirm => Localization.T("pg.class_reselect.confirm");

        private string _validationText = "";
        public string ValidationText
        {
            get => _validationText;
            private set { _validationText = value; OnPropertyChanged(); }
        }

        public ObservableCollection<ClassOptionVm> Classes { get; } = new();

        private ClassOptionVm? _selectedClass;
        public ClassOptionVm? SelectedClass
        {
            get => _selectedClass;
            private set
            {
                _selectedClass = value;
                OnPropertyChanged();
                ValidationText = "";
                (ConfirmCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }

        public ICommand ConfirmCommand { get; }
        public ICommand BackCommand { get; }

        public ViewModel_ClassReselectionPage(Character character, Action goBack)
        {
            _character = character;

            // Only classes that exist and the race allows (the removed one has no profile any more).
            foreach (var cls in ClassManager.GetAllowedClasses(character.Race))
                Classes.Add(new ClassOptionVm(cls, OnClassSelected));

            ConfirmCommand = new RelayCommand(ConfirmAsync, () => SelectedClass != null);
            BackCommand    = new RelayCommand(goBack);
        }

        private void OnClassSelected(ClassOptionVm chosen)
        {
            foreach (var opt in Classes)
                opt.IsSelected = opt == chosen;
            SelectedClass = chosen;
        }

        private async void ConfirmAsync()
        {
            if (SelectedClass is null)
            {
                ValidationText = Localization.T("pg.class_reselect.validation");
                return;
            }

            // The free choice off a removed class: no cooldown, the old class XP moves over.
            if (!ClassMigration.TryChooseNewClass(_character, SelectedClass.Class))
            {
                ValidationText = Localization.T("pg.class_reselect.validation");
                return;
            }

            if (ServerApiService.Token is not null)
            {
                bool saved = await ServerApiService.SaveCharacterAsync(_character);
                if (!saved)
                {
                    ValidationText = $"Could not save character to server: {ServerApiService.LastError}";
                    return;
                }
            }

            UserAccountService.CurrentCharacter = _character;
            SkillFactory.UpdateSkills(_character);
            GameService.StartSession(_character);
            Navigation.Current.Navigate(NavigationFrameType.Main, new Page_Game());
        }
    }
}
