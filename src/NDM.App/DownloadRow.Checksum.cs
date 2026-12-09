// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0: what a row shows about a pasted checksum (item 32) and about an FTP file's date on the server (item 34).</summary>
public sealed partial class DownloadRow
{
    private string? _pastedChecksum, _checksumActual;
    private string _checksumState = "";
    private long _checksumChecked, _checksumTotal;
    private DateTimeOffset? _serverDate;

    private bool ChecksumDiffers(DownloadJob job) => _pastedChecksum != job.PastedChecksum || _checksumState != job.ChecksumState || _checksumChecked != job.ChecksumCheckedBytes || _checksumTotal != job.ChecksumTotalBytes || _checksumActual != job.ChecksumActual || _serverDate != job.ServerDate;
    private void ApplyChecksum(DownloadJob job)
    {
        _pastedChecksum = job.PastedChecksum; _checksumState = job.ChecksumState; _checksumChecked = job.ChecksumCheckedBytes; _checksumTotal = job.ChecksumTotalBytes; _checksumActual = job.ChecksumActual; _serverDate = job.ServerDate;
    }

    /// <summary>The checksum the user pasted in its saved form (<c>sha-256:abc</c>); null when none.</summary>
    public string? PastedChecksum => _pastedChecksum;
    public string ChecksumState => _checksumState;
    public bool HasChecksum => _pastedChecksum is not null;
    /// <summary>The file's date on the FTP server; null for other downloads or when the server does not tell.</summary>
    public DateTimeOffset? ServerDate => _serverDate;
    public bool IsFtp => FtpAddress.IsFtpScheme(Url);
    public string ChecksumAlgorithm => UserChecksum.FromSaved(_pastedChecksum)?.DisplayName ?? "";
    /// <summary>The percent of the file read so far while the check runs.</summary>
    public int ChecksumPercent => _checksumTotal <= 0 ? 0 : (int)Math.Clamp(100.0 * _checksumChecked / _checksumTotal, 0, 100);
    public bool IsChecksumChecking => IsComplete && _checksumState == ChecksumStates.Checking;
    /// <summary>The result is a mismatch (or an unreadable file) that the user has not answered yet.</summary>
    public bool OffersChecksumChoice => IsComplete && _checksumState is ChecksumStates.Mismatch or ChecksumStates.Unreadable;
    public bool ChecksumProblem => IsComplete && _checksumState is ChecksumStates.Mismatch or ChecksumStates.Unreadable or ChecksumStates.Kept;
    /// <summary>One plain line about the check ("Checking the checksum… 42%", "Checksum OK", ...); null when there is nothing to say.</summary>
    public string? ChecksumText => !IsComplete || _pastedChecksum is null ? null : _checksumState switch
    {
        ChecksumStates.Checking => Loc.T("checksum.state.checking", ChecksumPercent.ToString(CultureInfo.CurrentCulture)),
        ChecksumStates.Ok => Loc.T("checksum.state.ok"),
        ChecksumStates.Mismatch => Loc.T("checksum.state.mismatch"),
        ChecksumStates.Kept => Loc.T("checksum.state.kept"),
        ChecksumStates.Unreadable => Loc.T("checksum.state.unreadable"),
        _ => null
    };
    /// <summary>The sentence above the three choices.</summary>
    public string ChecksumPanelText => _checksumState == ChecksumStates.Unreadable ? Loc.T("checksum.panel.unreadable") : Loc.T("checksum.panel.text", ChecksumAlgorithm);
    /// <summary>The two values side by side (selectable in the panel); empty when the file could not be read.</summary>
    public string ChecksumValuesText => ChecksumFlow.ValuesText(UserChecksum.FromSaved(_pastedChecksum), _checksumActual);
    /// <summary>What the user typed into the Checksum field of the properties, as shown back: the hex with its algorithm name.</summary>
    public string ChecksumFieldText => UserChecksum.FromSaved(_pastedChecksum) is { } c ? c.DisplayName + ": " + c.Hex : "";
}
