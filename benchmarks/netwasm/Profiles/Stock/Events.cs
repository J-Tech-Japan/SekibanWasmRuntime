using Sekiban.Dcb.Events;

namespace Demo.Stock;

public record Received(int Quantity) : IEventPayload;
public record Dispatched(int Quantity) : IEventPayload;
