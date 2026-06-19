using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Immortal33.Core;
using Immortal33.Core.Features;
using Immortal33.Core.Memory;

namespace Immortal33.Trainer.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly DispatcherTimer _watchdog;
    private PatternSet? _patterns;
    private TrainerSession? _session;

    public MainViewModel()
    {
        AttachCommand = new RelayCommand(Attach, () => !IsAttached);
        DetachCommand = new RelayCommand(Detach, () => IsAttached);
        SetFeatLevelCommand = new RelayCommand(ApplyFeatLevel, () => IsAttached);

        _watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _watchdog.Tick += (_, _) =>
        {
            if (IsAttached && _session is { IsAlive: false })
            {
                SetStatus("Game closed — detached.");
                Detach();
                return;
            }

            if (IsAttached && _session is not null)
                RefreshFeatureStatus();
        };
        _watchdog.Start();

        LoadPatterns();
    }

    public bool IsAttached
    {
        get => _isAttached;
        private set
        {
            if (Set(ref _isAttached, value))
            {
                OnPropertyChanged(nameof(ControlsEnabled));
                AttachCommand.RaiseCanExecuteChanged();
                DetachCommand.RaiseCanExecuteChanged();
                SetFeatLevelCommand.RaiseCanExecuteChanged();
            }
        }
    }
    private bool _isAttached;

    public bool ControlsEnabled => IsAttached;

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }
    private string _statusText = "Not attached.";

    // ---- Features ---------------------------------------------------------

    public bool DamageEnabled
    {
        get => _damageEnabled;
        set { if (Set(ref _damageEnabled, value)) ToggleDamage(value); }
    }
    private bool _damageEnabled;

    public int DamageMultiplier
    {
        get => _damageMultiplier;
        set
        {
            if (Set(ref _damageMultiplier, value))
            {
                OnPropertyChanged(nameof(DamageMultiplierLabel));
                _session?.DamageMultiplier.SetMultiplier(value);
            }
        }
    }
    private int _damageMultiplier = 5;
    public string DamageMultiplierLabel => $"{DamageMultiplier}x";
    public string DamageStatus { get => _damageStatus; private set => Set(ref _damageStatus, value); }
    private string _damageStatus = "-";

    public bool ResourceEnabled
    {
        get => _resourceEnabled;
        set { if (Set(ref _resourceEnabled, value)) ToggleResource(value); }
    }
    private bool _resourceEnabled;

    public int ResourceMultiplier
    {
        get => _resourceMultiplier;
        set
        {
            if (Set(ref _resourceMultiplier, value))
            {
                OnPropertyChanged(nameof(ResourceMultiplierLabel));
                _session?.ResourceMultiplier.SetMultiplier(value);
            }
        }
    }
    private int _resourceMultiplier = 10;
    public string ResourceMultiplierLabel => $"{ResourceMultiplier}x";
    public string ResourceStatus { get => _resourceStatus; private set => Set(ref _resourceStatus, value); }
    private string _resourceStatus = "-";

    public bool QuestEnabled
    {
        get => _questEnabled;
        set { if (Set(ref _questEnabled, value)) ToggleQuest(value); }
    }
    private bool _questEnabled;
    public string QuestStatus { get => _questStatus; private set => Set(ref _questStatus, value); }
    private string _questStatus = "-";

    public bool WeaponEnabled
    {
        get => _weaponEnabled;
        set { if (Set(ref _weaponEnabled, value)) ToggleWeapon(value); }
    }
    private bool _weaponEnabled;
    public string WeaponStatus { get => _weaponStatus; private set => Set(ref _weaponStatus, value); }
    private string _weaponStatus = "-";

    public int CurrentFeatLevel
    {
        get => _currentFeatLevel;
        set => Set(ref _currentFeatLevel, Math.Clamp(value, 0, 99));
    }
    private int _currentFeatLevel = 12;

    public int TargetFeatLevel
    {
        get => _targetFeatLevel;
        set => Set(ref _targetFeatLevel, Math.Clamp(value, 0, 99));
    }
    private int _targetFeatLevel = 12;

    public string FeatStatus { get => _featStatus; private set => Set(ref _featStatus, value); }
    private string _featStatus = "Set current level, run from main menu.";

    public RelayCommand AttachCommand { get; }
    public RelayCommand DetachCommand { get; }
    public RelayCommand SetFeatLevelCommand { get; }

    private void LoadPatterns()
    {
        try
        {
            _patterns = PatternLibrary.LoadDefault();
        }
        catch (Exception ex)
        {
            SetStatus("Patterns: " + ex.Message);
        }
    }

    private void Attach()
    {
        if (_patterns is null)
        {
            SetStatus("No pattern file.");
            return;
        }

        try
        {
            _session = TrainerSession.Attach(_patterns);
            if (_session is null)
            {
                SetStatus($"Launch {_patterns.Executable} first.");
                return;
            }

            IsAttached = true;
            SetStatus($"PID {_session.ProcessId}");
            _session.DamageMultiplier.SetMultiplier(DamageMultiplier);
            _session.ResourceMultiplier.SetMultiplier(ResourceMultiplier);
            RefreshFeatureStatus();
        }
        catch (Exception ex)
        {
            SetStatus("Attach failed: " + ex.Message);
        }
    }

    private void Detach()
    {
        _damageEnabled = false;
        _resourceEnabled = false;
        _questEnabled = false;
        _weaponEnabled = false;
        OnPropertyChanged(nameof(DamageEnabled));
        OnPropertyChanged(nameof(ResourceEnabled));
        OnPropertyChanged(nameof(QuestEnabled));
        OnPropertyChanged(nameof(WeaponEnabled));

        try { _session?.Dispose(); } catch { /* best effort */ }

        _session = null;
        IsAttached = false;
        DamageStatus = ResourceStatus = QuestStatus = WeaponStatus = "-";
        if (!StatusText.StartsWith("Game closed", StringComparison.Ordinal))
            SetStatus("Detached.");
    }

    private void ToggleDamage(bool on) => ToggleFeature(_session?.DamageMultiplier, on, () => _damageEnabled = false, nameof(DamageEnabled), "Damage");
    private void ToggleResource(bool on) => ToggleFeature(_session?.ResourceMultiplier, on, () => _resourceEnabled = false, nameof(ResourceEnabled), "Loot");
    private void ToggleQuest(bool on) => ToggleFeature(_session?.QuestFeatComplete, on, () => _questEnabled = false, nameof(QuestEnabled), "Quest");
    private void ToggleWeapon(bool on) => ToggleFeature(_session?.WeaponResource, on, () => _weaponEnabled = false, nameof(WeaponEnabled), "Weapon");

    private void ToggleFeature(FeatureBase? feature, bool on, Action revertToggle, string prop, string label)
    {
        if (_session is null || feature is null)
            return;
        try
        {
            if (on)
            {
                if (feature == _session.DamageMultiplier)
                {
                    _session.ResetHitCounters();
                    _session.DamageMultiplier.SetMultiplier(DamageMultiplier);
                }
                if (feature == _session.ResourceMultiplier)
                {
                    _session.ResetHitCounters();
                    _session.ResourceMultiplier.SetMultiplier(ResourceMultiplier);
                }
                feature.Enable();
            }
            else
            {
                feature.Disable();
            }
        }
        catch (Exception ex)
        {
            revertToggle();
            OnPropertyChanged(prop);
            SetStatus($"{label}: {ex.Message}");
        }
        finally
        {
            RefreshFeatureStatus();
        }
    }

    private void ApplyFeatLevel()
    {
        if (_session is null)
            return;

        try
        {
            var result = _session.SetFeatLevel(CurrentFeatLevel, TargetFeatLevel);
            FeatStatus = $"Set to {result.TargetLevel} @ 0x{result.ObjectAddress.ToInt64():X}";
            SetStatus("Feat level written — wait a few seconds for cloud save.");
        }
        catch (Exception ex)
        {
            FeatStatus = ex.Message;
            SetStatus("Feat failed.");
        }
    }

    private void RefreshFeatureStatus()
    {
        if (_session is null)
            return;

        DamageStatus = ShortStatus(_session.DamageMultiplier);
        ResourceStatus = ShortStatus(_session.ResourceMultiplier);
        QuestStatus = ShortStatus(_session.QuestFeatComplete);
        WeaponStatus = ShortStatus(_session.WeaponResource);
    }

    private static string ShortStatus(FeatureBase f) =>
        f.Status switch
        {
            FeatureStatus.Active => "Active",
            FeatureStatus.Ready => "Ready",
            FeatureStatus.PatternMissing => "Not found",
            FeatureStatus.Error => f.StatusDetail ?? "Error",
            _ => "-"
        };

    private void SetStatus(string text) => StatusText = text;

    public void OnWindowClosing()
    {
        _watchdog.Stop();
        _session?.Dispose();
        _session = null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
