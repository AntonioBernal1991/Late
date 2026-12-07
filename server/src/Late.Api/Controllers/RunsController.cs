using Late.Api.Auth;
using Late.Api.Data;
using Late.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Late.Api.Controllers;

/// <summary>
/// Envío de partidas (R06F01). Solo para jugadores registrados (R05). Acepta varias de golpe porque el
/// juego guarda en SQLite las jugadas sin conexión y las envía todas al recuperarla.
/// <para>
/// El servidor no se fía del cliente: comprueba que el tiempo es posible en ese nivel, que una victoria
/// no dura más que la canción y que el nivel estaba desbloqueado para la cuenta. Cada partida
/// rechazada vuelve con su motivo (<see cref="RejectReasons"/>).
/// </para>
/// </summary>
[ApiController]
[Route("api/runs")]
[Authorize]
public class RunsController(LateDbContext db, TimeProvider clock) : ControllerBase
{
    public const int MaxRunsPerRequest = 100;

    /// <summary>La canción más larga dura unos minutos; una hora ya es imposible.</summary>
    public const double MaxSeconds = 3600;

    /// <summary>Margen para relojes de móvil un poco adelantados.</summary>
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    /// <summary>Margen sobre la duración de la canción: el juego mide con el reloj de frames, no con el del audio.</summary>
    public const decimal MusicTolerance = 1.0m;

    [HttpPost]
    [ProducesResponseType<SubmitRunsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Submit(SubmitRunsRequest request)
    {
        List<RunSubmission> runs = request.Runs ?? new();
        if (runs.Count == 0 || runs.Count > MaxRunsPerRequest)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [nameof(request.Runs)] = [$"Entre 1 y {MaxRunsPerRequest} partidas por envío."]
            }));
        }

        int userId = User.UserId();
        DateTime latestAllowed = clock.GetUtcNow().UtcDateTime + FutureTolerance;
        Dictionary<int, Level> levelsByOrder = await db.Levels.AsNoTracking().ToDictionaryAsync(l => l.Order);

        // Niveles que la cuenta ya ha ganado alguna vez (desbloquean el siguiente).
        HashSet<int> wonLevelOrders = (await db.Runs
                .Where(r => r.UserId == userId && r.BeatTheMusic)
                .Select(r => r.Level!.Order)
                .Distinct()
                .ToListAsync())
            .ToHashSet();

        var response = new SubmitRunsResponse();
        var accepted = new Run?[runs.Count];

        // Por nivel y fecha: una victoria en Run0 de este mismo envío desbloquea las partidas de Run1.
        IEnumerable<int> order = Enumerable.Range(0, runs.Count)
            .OrderBy(i => runs[i].LevelOrder)
            .ThenBy(i => runs[i].PlayedAtUtc);
        foreach (int i in order)
        {
            RunSubmission submission = runs[i];
            DateTime playedAt = TruncateToMilliseconds(AsUtc(submission.PlayedAtUtc));
            string? reason = Validate(submission, playedAt, latestAllowed, levelsByOrder, wonLevelOrders, out Level? level);
            if (reason != null)
            {
                response.RejectedRuns.Add(new RejectedRun { Index = i, Reason = reason });
                continue;
            }

            if (submission.BeatTheMusic) wonLevelOrders.Add(level!.Order);
            accepted[i] = new Run
            {
                UserId = userId,
                LevelId = level!.Id,
                TimeSeconds = Seconds(submission.ElapsedSeconds),
                BeatTheMusic = submission.BeatTheMusic,
                PlayedAtUtc = playedAt,
            };
        }
        response.RejectedRuns.Sort((a, b) => a.Index.CompareTo(b.Index));
        response.Rejected = response.RejectedRuns.Count;

        // Reenvíos: misma partida (usuario, nivel, fecha) ya guardada, o repetida en este mismo envío.
        List<Run> valid = accepted.Where(r => r != null).Select(r => r!).ToList();
        List<DateTime> dates = valid.Select(r => r.PlayedAtUtc).Distinct().ToList();
        var stored = (await db.Runs
                .Where(r => r.UserId == userId && dates.Contains(r.PlayedAtUtc))
                .Select(r => new { r.LevelId, r.PlayedAtUtc })
                .ToListAsync())
            .Select(r => (r.LevelId, r.PlayedAtUtc))
            .ToHashSet();

        foreach (Run run in valid)
        {
            if (!stored.Add((run.LevelId, run.PlayedAtUtc)))
            {
                response.AlreadyStored++;
                continue;
            }
            db.Runs.Add(run);
            response.Accepted++;
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Otro envío con las mismas partidas se ha guardado a la vez. Al reintentar saldrán como AlreadyStored.
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Envío simultáneo de las mismas partidas. Reintenta.");
        }
        return Ok(response);
    }

    /// <summary>Devuelve el motivo de rechazo (<see cref="RejectReasons"/>) o null si la partida es válida.</summary>
    private static string? Validate(RunSubmission run, DateTime playedAt, DateTime latestAllowed,
        Dictionary<int, Level> levelsByOrder, HashSet<int> wonLevelOrders, out Level? level)
    {
        if (!levelsByOrder.TryGetValue(run.LevelOrder, out level)) return RejectReasons.UnknownLevel;
        if (!(run.ElapsedSeconds > 0 && run.ElapsedSeconds <= MaxSeconds)) return RejectReasons.InvalidTime;
        if (playedAt > latestAllowed) return RejectReasons.FutureDate;

        decimal seconds = Seconds(run.ElapsedSeconds);
        if (seconds < level.MinSeconds) return RejectReasons.TooFast;
        if (run.BeatTheMusic && seconds > level.MusicSeconds + MusicTolerance) return RejectReasons.WinAfterMusic;

        // El primer nivel siempre está abierto; los demás, si se ha ganado el anterior.
        bool unlocked = run.LevelOrder == levelsByOrder.Keys.Min() || wonLevelOrders.Contains(run.LevelOrder - 1);
        return unlocked ? null : RejectReasons.LevelLocked;
    }

    /// <summary>Los tiempos se guardan con dos decimales (DECIMAL(6,2)).</summary>
    private static decimal Seconds(double value) => Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);

    /// <summary>Una fecha sin zona («2026-11-16T18:30:05») se toma como UTC, no como hora local del servidor.</summary>
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

    /// <summary>La columna guarda milisegundos: se recorta igual para que la comparación de reenvíos sea exacta.</summary>
    private static DateTime TruncateToMilliseconds(DateTime value) =>
        new(value.Ticks - value.Ticks % TimeSpan.TicksPerMillisecond, value.Kind);
}
