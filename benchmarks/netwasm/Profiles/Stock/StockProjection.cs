using Sekiban.Dcb;
using Sekiban.Dcb.Common;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.MultiProjections;
using Sekiban.Dcb.Tags;

namespace Demo.Stock;

public record StockProjection(int Quantity) : IMultiProjector<StockProjection>
{
    public static string MultiProjectorName => nameof(StockProjection);
    public static string MultiProjectorVersion => "1.0.0";
    public static StockProjection GenerateInitialPayload() => new(0);

    public static StockProjection Project(StockProjection payload, Event ev, List<ITag> tags,
        DcbDomainTypes domainTypes, SortableUniqueId safeWindowThreshold) => ev.Payload switch
    {
        Received r => payload with { Quantity = checked(payload.Quantity + r.Quantity) },
        Dispatched d => payload with { Quantity = checked(payload.Quantity - d.Quantity) },
        _ => payload
    };
}
