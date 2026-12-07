using GreenCharge.Domain;
using GreenCharge.Domain.Chargers;
using GreenCharge.Domain.Reservations;
using GreenCharge.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GreenCharge.Infrastructure.Reservations;

/// <summary>Reservation use cases on top of <see cref="AppDbContext"/>. All instants are normalised to UTC (Npgsql requires offset 0).</summary>
public sealed class ReservationService(AppDbContext db, TimeProvider timeProvider)
{
    /// <summary>First key of <c>pg_advisory_xact_lock(int, int)</c>, so reservation locks never clash with other advisory locks.</summary>
    private const int ReservationLockNamespace = 1001;

    public async Task<IReadOnlyList<Charger>> GetChargersAsync(CancellationToken cancellationToken) =>
        await db.Chargers.AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);

    public async Task<Charger> GetChargerAsync(int id, CancellationToken cancellationToken) =>
        await db.Chargers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw ChargerNotFound(id);

    /// <summary>Active reservations of a charger that overlap <c>[from, to)</c>.</summary>
    public async Task<IReadOnlyList<Reservation>> GetChargerReservationsAsync(
        int chargerId,
        TimeRange range,
        CancellationToken cancellationToken)
    {
        if (!await db.Chargers.AnyAsync(c => c.Id == chargerId, cancellationToken))
        {
            throw ChargerNotFound(chargerId);
        }

        return await ActiveOverlapping(chargerId, Utc(range))
            .AsNoTracking()
            .OrderBy(r => r.StartUtc)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Time ranges of active reservations of a charger that overlap <c>[from, to)</c>.</summary>
    public async Task<IReadOnlyList<TimeRange>> GetBusyRangesAsync(
        int chargerId,
        TimeRange range,
        CancellationToken cancellationToken) =>
        (await GetChargerReservationsAsync(chargerId, range, cancellationToken)).Select(r => r.Range).ToList();

    /// <summary>The client's active reservations that have not ended yet, soonest first.</summary>
    public async Task<IReadOnlyList<Reservation>> GetMineAsync(Guid clientId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();

        return await db.Reservations
            .AsNoTracking()
            .Include(r => r.Charger)
            .Where(r => r.ClientId == clientId && r.Status == ReservationStatus.Active && r.EndUtc > now)
            .OrderBy(r => r.StartUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<Reservation> CreateAsync(
        Guid clientId,
        int chargerId,
        DateTimeOffset start,
        int durationHours,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();

        IReadOnlyList<ReservationError> errors = ReservationRules.Validate(start, durationHours, now);
        if (errors.Count > 0)
        {
            throw new ReservationValidationException(errors);
        }

        // Tracked, so EF fixes up reservation.Charger and the response can include the charger name.
        _ = await db.Chargers.FindAsync([chargerId], cancellationToken) ?? throw ChargerNotFound(chargerId);

        Reservation reservation = Reservation.Create(chargerId, clientId, start, durationHours, now);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Serialises creates per charger, so the check below and the insert are atomic for this API. Without it,
        // concurrent inserts waiting on the same EXCLUDE constraint can deadlock (40P01) instead of failing cleanly.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock({ReservationLockNamespace}, {chargerId})",
            cancellationToken);

        // Friendly answer with conflicts and the next free start; the EXCLUDE constraint is the actual guarantee.
        await ThrowIfConflictAsync(reservation, cancellationToken);

        db.Reservations.Add(reservation);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception.IsExclusionViolation())
        {
            // Another writer (outside this lock, e.g. a manual INSERT) took the slot.
            await transaction.RollbackAsync(cancellationToken);
            db.Entry(reservation).State = EntityState.Detached;
            await ThrowIfConflictAsync(reservation, cancellationToken);

            // The conflicting reservation was cancelled in the meantime: the slot is free again, retrying is up to the client.
            throw new ReservationConflictException([], reservation.StartUtc);
        }

        return reservation;
    }

    /// <summary>Soft delete. Someone else's reservation is reported as not found, so ids cannot be probed.</summary>
    public async Task CancelAsync(Guid clientId, Guid reservationId, CancellationToken cancellationToken)
    {
        Reservation reservation = await db.Reservations
            .SingleOrDefaultAsync(r => r.Id == reservationId && r.ClientId == clientId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.ReservationNotFound, $"Reservation {reservationId} was not found.");

        reservation.Cancel(timeProvider.GetUtcNow());

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ThrowIfConflictAsync(Reservation reservation, CancellationToken cancellationToken)
    {
        TimeRange requested = reservation.Range;

        // Everything that ends after the requested start: the overlapping ranges plus the later ones that NextFreeStart must skip.
        List<TimeRange> busy = (await db.Reservations
                .AsNoTracking()
                .Where(r => r.ChargerId == reservation.ChargerId
                    && r.Status == ReservationStatus.Active
                    && r.EndUtc > requested.Start)
                .OrderBy(r => r.StartUtc)
                .Select(r => new { r.StartUtc, r.EndUtc })
                .ToListAsync(cancellationToken))
            .Select(r => new TimeRange(r.StartUtc, r.EndUtc))
            .ToList();

        List<TimeRange> conflicts = busy.Where(requested.Overlaps).ToList();
        if (conflicts.Count > 0)
        {
            throw new ReservationConflictException(conflicts, ReservationRules.NextFreeStart(requested, busy));
        }
    }

    private IQueryable<Reservation> ActiveOverlapping(int chargerId, TimeRange range) =>
        db.Reservations.Where(r => r.ChargerId == chargerId
            && r.Status == ReservationStatus.Active
            && r.StartUtc < range.End
            && r.EndUtc > range.Start);

    private static TimeRange Utc(TimeRange range) => new(range.Start.ToUniversalTime(), range.End.ToUniversalTime());

    private static DomainException ChargerNotFound(int id) =>
        new(ErrorCodes.ChargerNotFound, $"Charger {id} was not found.");
}
