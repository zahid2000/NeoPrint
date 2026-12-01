using NeoPrint.Application.Abstractions;
using NeoPrint.Application.Refunds;
using NeoPrint.Domain.Common;
using NeoPrint.Domain.Incidents;
using NeoPrint.Domain.Supplies;

namespace NeoPrint.Application.Supplies;

/// <summary>
/// What every way out of the warehouse has in common (T-520): a refill, a
/// "Toner dəyişdirildi", a finished task and a movement typed on the panel all
/// move the count the same way, and an item that falls under its minimum is put
/// before the administrators there and then - not an hour later, when the
/// <see cref="CheckInventoryLowStockCommand"/> sweep comes round.
/// </summary>
public sealed class InventoryShelf
{
    private readonly IInventoryRepository _inventory;
    private readonly IncidentReporter _incidents;
    private readonly IClock _clock;

    public InventoryShelf(IInventoryRepository inventory, IncidentReporter incidents, IClock clock)
    {
        _inventory = inventory;
        _incidents = incidents;
        _clock = clock;
    }

    public static string LowStockKey(Guid itemId) => $"inventory-low:{itemId:N}";

    /// <summary>
    /// Takes what went into a kiosk off the shelf, in the caller's transaction.
    /// </summary>
    /// <param name="quantity">The units the operator said; when left out, what <paramref name="sheetsAdded"/> comes to, or one.</param>
    /// <param name="sheetsAdded">For paper: the sheets the tray grew by. A tray that did not grow takes nothing.</param>
    /// <returns>The movement written, or null when nothing left the shelf.</returns>
    /// <exception cref="NotFoundException">No such item.</exception>
    /// <exception cref="DomainException">More than the shelf holds.</exception>
    public async Task<InventoryMovement?> UseAtKioskAsync(
        Guid itemId,
        decimal? quantity,
        int? sheetsAdded,
        Guid by,
        Guid kioskId,
        Guid? taskId,
        string? note,
        CancellationToken cancellationToken)
    {
        var item = await _inventory.FindByIdAsync(itemId, cancellationToken).ConfigureAwait(false)
                   ?? throw new NotFoundException("inventoryItem");
        var units = quantity ?? (sheetsAdded is { } sheets ? item.UnitsFor(sheets) : null) ?? 1;

        if (units == 0)
        {
            return null;
        }

        var used = item.Move(InventoryMovementType.UsedAtKiosk, units, by, _clock.UtcNow, kioskId, taskId, note);

        await _inventory.UpdateAsync(item, cancellationToken).ConfigureAwait(false);
        await _inventory.AddMovementAsync(used, cancellationToken).ConfigureAwait(false);
        await TellAsync(item, cancellationToken).ConfigureAwait(false);

        return used;
    }

    /// <summary>
    /// The incident of an item below its minimum: opened once while it lasts
    /// (the panel shows it, and it is e-mailed like any High incident), closed
    /// by the system when the count is back.
    /// </summary>
    /// <returns>Whether the item is low.</returns>
    public async Task<bool> TellAsync(InventoryItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!item.IsLow)
        {
            await _incidents
                .ResolveAsync(LowStockKey(item.Id), new UserMessage("incidents.resolution.inventoryRestocked"), cancellationToken)
                .ConfigureAwait(false);

            return false;
        }

        await _incidents
            .RaiseAsync(
                IncidentType.Other,
                IncidentSeverity.High,
                UserMessage.Of(
                    "incidents.inventory.low", ("item", item.Name), ("sku", item.Sku), ("stock", item.Stock), ("min", item.MinStock), ("unit", InventoryUnitNames.Normalize(item.Unit))),
                LowStockKey(item.Id),
                cancellationToken,
                kioskId: null,
                nameof(InventoryItem),
                item.Id)
            .ConfigureAwait(false);

        return true;
    }
}
