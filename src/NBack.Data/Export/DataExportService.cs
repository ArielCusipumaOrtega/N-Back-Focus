using System.Globalization;
using System.Text;
using System.Text.Json;
using NBack.Data.Models;
using NBack.Data.Repositories;

namespace NBack.Data.Export;

/// <summary>
/// Exportación científica a CSV (sesiones y ensayos) y respaldo/restauración JSON portable.
/// </summary>
public sealed class DataExportService(INBackRepository repository)
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public async Task<string> ExportSessionsCsvAsync(Guid profileId, CancellationToken ct = default)
    {
        var sessions = await repository.GetSessionsAsync(profileId, ct: ct).ConfigureAwait(false);
        var sb = new StringBuilder();
        sb.AppendLine("SessionId,StartedAtUtc,DurationSeconds,Mode,NLevel,NextNLevel,AdaptiveOutcome,TrialCount,StimulusMs,IsiMs,LureRate,CombinedAccuracy,CombinedDPrime,AvgReactionTimeMs,Seed");

        foreach (var s in sessions.OrderBy(x => x.StartedAtUtc))
        {
            sb.Append(s.Id).Append(',')
              .Append(s.StartedAtUtc.ToString("O", CultureInfo.InvariantCulture)).Append(',')
              .Append(s.DurationSeconds.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(EscapeCsv(s.Mode.ToString())).Append(',')
              .Append(s.NLevel.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.NextNLevel.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(EscapeCsv(s.AdaptiveOutcome.ToString())).Append(',')
              .Append(s.TrialCount.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.StimulusMs.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.IsiMs.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.LureRate.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
              .Append(s.CombinedAccuracy.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
              .Append(s.CombinedDPrime.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
              .Append(s.AvgReactionTimeMs?.ToString("F1", CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
              .Append(s.Seed.ToString(CultureInfo.InvariantCulture))
              .AppendLine();
        }

        return sb.ToString();
    }

    public async Task<string> ExportTrialsCsvAsync(Guid profileId, CancellationToken ct = default)
    {
        var details = await repository.GetAllSessionDetailsAsync(profileId, ct).ConfigureAwait(false);
        var sb = new StringBuilder();
        sb.AppendLine("SessionId,StartedAtUtc,Mode,NLevel,TrialIndex,Position,Audio,Color,Shape,Arithmetic,ExpectedMatches,LureModalities,UserResponses,PosRtMs,AudioRtMs,ColorRtMs,ShapeRtMs,ArithmeticRtMs");

        foreach (var d in details.OrderBy(x => x.Summary.StartedAtUtc))
        {
            foreach (var t in d.Trials)
            {
                sb.Append(d.Summary.Id).Append(',')
                  .Append(d.Summary.StartedAtUtc.ToString("O", CultureInfo.InvariantCulture)).Append(',')
                  .Append(d.Summary.Mode).Append(',')
                  .Append(d.Summary.NLevel.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(t.TrialIndex.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(t.PositionValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.AudioValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ColorValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ShapeValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ArithmeticValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append((int)t.ExpectedMatches).Append(',')
                  .Append((int)t.LureModalities).Append(',')
                  .Append((int)t.UserResponses).Append(',')
                  .Append(t.PosReactionMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.AudioReactionMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ColorReactionMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ShapeReactionMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
                  .Append(t.ArithmeticReactionMs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty)
                  .AppendLine();
            }
        }

        return sb.ToString();
    }

    public async Task<string> ExportProfileBackupJsonAsync(Guid profileId, CancellationToken ct = default)
    {
        var profile = await repository.GetProfileByIdAsync(profileId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Perfil {profileId} no encontrado.");

        var modeStates = await repository.GetAllModeStatesAsync(profileId, ct).ConfigureAwait(false);
        var achievements = await repository.GetUnlockedAchievementsAsync(profileId, ct).ConfigureAwait(false);
        var sessions = await repository.GetAllSessionDetailsAsync(profileId, ct).ConfigureAwait(false);

        var document = new ProfileBackupDocument(
            SchemaVersion: 1,
            ExportedAtUtc: DateTimeOffset.UtcNow,
            Profile: profile,
            ModeStates: modeStates,
            Achievements: achievements,
            Sessions: sessions);

        return JsonSerializer.Serialize(document, PrettyJsonOptions);
    }

    public async Task<ImportBackupSummary> ImportProfileBackupJsonAsync(string json, CancellationToken ct = default)
    {
        var document = JsonSerializer.Deserialize<ProfileBackupDocument>(json, PrettyJsonOptions)
            ?? throw new InvalidDataException("El archivo JSON de respaldo no es válido.");

        if (document.SchemaVersion < 1)
            throw new InvalidDataException("Versión de esquema de respaldo no soportada.");

        return await repository.ImportBackupAsync(document, ct).ConfigureAwait(false);
    }

    private static string EscapeCsv(string value)
    {
        if (!value.Contains(',') && !value.Contains('"') && !value.Contains('\n'))
            return value;

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
