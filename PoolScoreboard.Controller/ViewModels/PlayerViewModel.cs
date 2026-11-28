using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PoolScoreboard.Core;
using PoolScoreboard.Core.Models;

namespace PoolScoreboard.Controller.ViewModels;

/// <summary>
/// Match-setup fields for one player. The values are written into GameManager's state as they are
/// typed (see <see cref="GameManager.SetPlayerDetails" />) rather than into a <c>Player</c> this
/// screen owns, so the preview the overlay renders and the match that starts from these fields are
/// the same lock-protected players. Live-game state (score, ball group, current shooter) lives on
/// <see cref="GameViewModel"/>, mirrored from the authoritative GameManager once the match starts.
/// <para>
/// The end-cap icon is one of those fields, so the three buttons that set it are this side's own commands rather than
/// the screen's suffixed with "Home" or "Away": the setup table defines the cell once and shows it twice, and each copy
/// has to talk to the side it is showing.
/// </para>
/// </summary>
public partial class PlayerViewModel : ObservableObject
{
    private readonly GameManager _gameManager;
    private readonly bool _isHome;
    private readonly Action? _persist;
    private readonly Func<string?, string?>? _loadSavedPlayerIcon;

    /// <summary>Owner for the flag picker the icon buttons open; null when there is no window (tests).</summary>
    private readonly Window? _owner;

    /// <summary>Suppresses the push-to-state handlers while restored or picked values are seeded.</summary>
    private bool _restoring;

    [ObservableProperty]
    private string teamName = string.Empty;

    [ObservableProperty]
    private string playerName = string.Empty;

    [ObservableProperty]
    private int raceToTarget = 5;

    [ObservableProperty]
    private string? endCapIconDataUri;

    /// <summary>
    /// The roster entry the operator picked for this side. Setting it fills every field (and the
    /// remembered icon) in one go; it is cleared whenever the picker's list is rebuilt.
    /// </summary>
    [ObservableProperty]
    private SavedPlayerOption? savedPlayer;

    public PlayerViewModel(
        GameManager gameManager,
        bool isHome,
        Player? restored = null,
        Action? persist = null,
        Func<string?, string?>? loadSavedPlayerIcon = null,
        Window? owner = null)
    {
        _gameManager = gameManager;
        _isHome = isHome;
        _persist = persist;
        _loadSavedPlayerIcon = loadSavedPlayerIcon;
        _owner = owner;

        // These values are already in GameManager (restored from the saved profile), so the pushes are
        // suppressed rather than re-raised as no-op mutations.
        if (restored != null)
        {
            _restoring = true;
            try
            {
                TeamName = restored.TeamName;
                PlayerName = restored.Name;
                RaceToTarget = restored.RaceToTarget;
                EndCapIconDataUri = restored.EndCapIcon;
            }
            finally
            {
                _restoring = false;
            }
        }
    }

    partial void OnTeamNameChanged(string value) => PushToState();

    partial void OnPlayerNameChanged(string value) => PushToState();

    partial void OnRaceToTargetChanged(int value) => PushToState();

    partial void OnEndCapIconDataUriChanged(string? value) => PushToState();

    partial void OnSavedPlayerChanged(SavedPlayerOption? value)
    {
        if (value == null)
            return;

        // One push for the whole side rather than one per field: picking a saved player is one edit.
        _restoring = true;
        try
        {
            PlayerName = value.Name;
            TeamName = value.TeamName;
            RaceToTarget = value.RaceToTarget;
            EndCapIconDataUri = _loadSavedPlayerIcon?.Invoke(value.Id);
        }
        finally
        {
            _restoring = false;
        }

        PushToState();
    }

    // Each edit re-sends all four fields; GameManager writes only what actually changed (the icon),
    // so re-sending the untouched ones doesn't churn the overlay's cached artwork.
    private void PushToState()
    {
        if (_restoring)
            return;

        _gameManager.SetPlayerDetails(_isHome, PlayerName, TeamName, RaceToTarget, EndCapIconDataUri);
        _persist?.Invoke();
    }

    // --- The end-cap icon: this side's artwork, so this side's buttons ---

    [RelayCommand]
    private void PickIcon()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose End-Cap Icon (Team Logo / Flag)",
            Filter = "Image files (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp"
        };
        if (dialog.ShowDialog() != true)
            return;

        var bytes = File.ReadAllBytes(dialog.FileName);
        if (bytes.Length > 1_500_000)
        {
            MessageBox.Show("Please choose an image smaller than 1.5 MB.", "Icon too large",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var mime = Path.GetExtension(dialog.FileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => "application/octet-stream"
        };
        EndCapIconDataUri = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }

    [RelayCommand]
    private void PickFlag()
    {
        var picker = new FlagPickerWindow { Owner = _owner };
        if (picker.ShowDialog() != true || picker.SelectedEntry == null)
            return;

        var resourceStream = Application.GetResourceStream(picker.SelectedEntry.PackUri)
            ?? throw new InvalidOperationException($"Bundled flag resource not found: {picker.SelectedEntry.PackUri}");

        using var stream = resourceStream.Stream;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        EndCapIconDataUri = $"data:image/svg+xml;base64,{Convert.ToBase64String(memory.ToArray())}";
    }

    [RelayCommand]
    private void ClearIcon() => EndCapIconDataUri = null;
}
