using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.ViewModels;

internal sealed record KeyChoice(PhysicalKey Key, string Name)
{
    public override string ToString() => Name;
}

/// <summary>The values in the "Switch changed" window.</summary>
internal sealed partial class SwitchChangeDraft : ObservableObject
{
    private readonly PhysicalKey _key;
    private readonly KeyboardProfile _profile;
    private readonly IReadOnlyList<KeyboardProfile> _profiles;
    private readonly Func<DateTime> _now;

    public SwitchChangeDraft(PhysicalKey key, KeyboardLayout layout, KeyboardProfile profile,
        IReadOnlyList<KeyboardProfile> profiles, Func<DateTime>? now = null)
    {
        _key = key;
        _profile = profile;
        _profiles = profiles;
        _now = now ?? (() => DateTime.Now);
        OtherKeys = layout.Keys.Where(geometry => geometry.Key is { } other && other != key)
            .Select(geometry => new KeyChoice(geometry.Key!.Value, KeyboardLayouts.NameFor(geometry.Key.Value)))
            .ToArray();
        SetNow();
    }

    public string KeyName => KeyboardLayouts.NameFor(_key);
    public IReadOnlyList<KeyChoice> OtherKeys { get; }
    public bool IsSwap => Kind == 0;
    public bool HasDebounce => _profiles.Any(profile => HasOverride(profile, _key) ||
        (Other is { } other && HasOverride(profile, other)));
    public string DebounceAction => IsSwap ? "Move the debounce with the switch" : "Use the default debounce for the new switch";
    public string DebounceText => DescribeDebounce();
    public bool HasError => Error.Length != 0;

    private PhysicalKey? Other => IsSwap ? OtherKey?.Key : null;

    /// <summary>0 is a swap between two keys, 1 a new switch.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSwap), nameof(HasDebounce), nameof(DebounceAction), nameof(DebounceText))]
    private int _kind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDebounce), nameof(DebounceText))]
    private KeyChoice? _otherKey;

    [ObservableProperty]
    private DateTime? _date;

    [ObservableProperty]
    private string _time = "";

    [ObservableProperty]
    private bool _moveDebounce = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    /// <summary>Shows a time typed as 1730 or 930 in the usual form. Anything unreadable stays for the user to fix.</summary>
    public void TidyTime()
    {
        if (MomentInput.TryReadTime(Time, out TimeOnly time))
        {
            Time = FormatTime(time);
        }
    }

    /// <summary>Takes a typed date, or returns false when the date picker should read it.</summary>
    public bool TryTypeDate(string text, CultureInfo culture)
    {
        // The picker writes the chosen date in its own long form, which is not new input.
        if (DateTime.TryParse(text, culture, DateTimeStyles.None, out DateTime shown) && shown.Date == Date?.Date ||
            !MomentInput.TryReadDate(text, _now(), culture, out DateTime date))
        {
            return false;
        }

        // Clearing first makes the picker rewrite its text when the date is the same.
        Date = null;
        Date = date;
        Error = "";
        return true;
    }

    public void ReportUnreadableDate() => Error = $"The date could not be read. Type it like {DateExample(CultureInfo.CurrentCulture)}.";

    public string WhenHint => $"You can also type it short, like {DateExample(CultureInfo.CurrentCulture)} and 1730.";

    private static string DateExample(CultureInfo culture) => MomentInput.IsDayFirst(culture) ? "3112" : "1231";

    private static string FormatTime(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public void SetNow()
    {
        DateTime now = _now();
        Date = now.Date;
        Time = FormatTime(TimeOnly.FromDateTime(now));
        Error = "";
    }

    /// <summary>Reads the finished values, or sets <see cref="Error"/>.</summary>
    public bool TryRead(out PhysicalKey? other, out DateTimeOffset changedAt)
    {
        other = Other;
        changedAt = default;
        if (IsSwap && other is null)
        {
            Error = $"Choose the key you swapped {KeyName} with.";
            return false;
        }
        if (Date is not { } date)
        {
            Error = "Choose the date of the change.";
            return false;
        }
        if (!MomentInput.TryReadTime(Time, out TimeOnly time))
        {
            Error = "Enter the time as hours and minutes, like 17:30 or 1730.";
            return false;
        }
        Time = FormatTime(time);

        DateTime local = DateTime.SpecifyKind(date.Date + time.ToTimeSpan(), DateTimeKind.Local);
        if (local > _now())
        {
            Error = "The change cannot be in the future.";
            return false;
        }

        changedAt = new DateTimeOffset(local);
        Error = "";
        return true;
    }

    /// <summary>Exchanges the per-key debounce of two keys in every profile, or clears it for a new switch.</summary>
    public static void MoveOverrides(IEnumerable<KeyboardProfile> profiles, PhysicalKey key, PhysicalKey? other)
    {
        string address = KeyAddress.Format(key);
        foreach (KeyboardProfile profile in profiles)
        {
            bool had = profile.KeyThresholdsMs.Remove(address, out int threshold);
            if (other is not { } swapped)
            {
                continue;
            }

            string otherAddress = KeyAddress.Format(swapped);
            if (profile.KeyThresholdsMs.Remove(otherAddress, out int otherThreshold))
            {
                profile.KeyThresholdsMs[address] = otherThreshold;
            }
            if (had)
            {
                profile.KeyThresholdsMs[otherAddress] = threshold;
            }
        }
    }

    private static bool HasOverride(KeyboardProfile profile, PhysicalKey key) =>
        profile.KeyThresholdsMs.ContainsKey(KeyAddress.Format(key));

    private string DescribeDebounce()
    {
        var after = new KeyboardProfile
        {
            DefaultThresholdMs = _profile.DefaultThresholdMs,
            KeyThresholdsMs = new Dictionary<string, int>(_profile.KeyThresholdsMs)
        };
        MoveOverrides([after], _key, Other);
        string Change(PhysicalKey key) =>
            $"{KeyboardLayouts.NameFor(key)} {_profile.GetThreshold(key)} → {after.GetThreshold(key)} ms";
        string changes = Other is { } other ? $"{Change(_key)}, {Change(other)}" : Change(_key);
        return _profiles.Count > 1 ? $"{changes} in {_profile.Name}. Other profiles change the same way." : $"{changes}.";
    }
}
