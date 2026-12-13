"""Representative paths through the internal guest. No event store is accessed."""
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent
NO_PROJECTOR = {
    "EquipmentItemRegistered", "EquipmentItemRetired", "EquipmentCheckedOut",
    "EquipmentItemAssigned", "EquipmentReservationCancelled", "EquipmentReservationCreated", "EquipmentReturned"
}
UNCHANGED = NO_PROJECTOR | {"ReservationDetailsUpdated"}


def streams():
    start, end = "2026-01-02T12:00:00Z", "2026-01-02T13:00:00Z"
    user, room, reservation, approval, approver, equipment, item, booking = [
        f"00000000-0000-0000-0000-{i:012}" for i in range(1, 9)]
    cases = []

    def event(kind, **fields):
        return {"type": kind, "payload": fields}

    def add(name, *events):
        cases.append({"projector": name, "events": list(events)})

    for name in ("WeatherForecastProjector", "WeatherForecastProjection"):
        add(name, event("WeatherForecastCreated", forecastId="a", location="Tokyo", temperatureC=23,
                        summary="sun", createdAt=start),
            event("WeatherForecastLocationUpdated", forecastId="a", newLocation="大阪", updatedAt=end),
            event("WeatherForecastDeleted", forecastId="a", deletedAt=end))

    common = dict(roomId=room, capacity=8, location="東京", equipment=["Screen"], requiresApproval=True)
    add("RoomProjector", event("RoomCreated", **common, name="A"), event("RoomUpdated", **common, name="B"),
        event("RoomDeactivated", roomId=room, reason="Repair", deactivatedAt=start),
        event("RoomReactivated", roomId=room, reason="Ready", reactivatedAt=end))

    slot = dict(roomId=room, reservationId=reservation, startTime=start, endTime=end)
    meeting = dict(**slot, organizerId=user, purpose="Planning")
    draft = event("ReservationDraftCreated", **meeting, organizerName="Ada")
    hold = event("ReservationHoldCommitted", **meeting, organizerName="Ada",
                 requiresApproval=True, approvalRequestId=approval, approvalRequestComment="OK")
    confirm = event("ReservationConfirmed", **meeting, confirmedAt=start, approvalDecisionComment="OK")
    cancel = event("ReservationCancelled", **slot, cancelledAt=end, reason="Cancelled")
    reject = event("ReservationRejected", reservationId=reservation, roomId=room,
                   approvalRequestId=approval, rejectedAt=start, reason="Conflict")
    expire = event("ReservationExpiredCommitted", **slot, expiredAt=end, reason="Timeout",
                   poolId=None, holdId=None, approvalRequestId=approval)
    details = event("ReservationDetailsUpdated", roomId=room, reservationId=reservation, title="Changed",
                    description="Planning", attendeeCount=3, hasExternalGuests=False, requiredEquipment={"TV": 1})
    add("ReservationProjector", draft, details, hold, confirm, cancel)
    for terminal in (reject, expire):
        add("ReservationProjector", draft, hold, terminal)
    for terminal in (cancel, expire):
        add("ReservationProjector", draft, terminal)
    add("ReservationProjector", draft, hold, cancel)
    for terminal in (cancel, reject, expire):
        add("RoomReservationsProjector", hold, confirm, terminal)
        add("RoomDailyActivityProjector", confirm, terminal)
    add("UserMonthlyReservationProjector", draft, reject)
    for decision in (0, 1):
        add("ApprovalRequestProjector",
            event("ApprovalFlowStarted", approvalRequestId=approval, reservationId=reservation, roomId=room,
                  requesterId=user, approverIds=[approver], requestedAt=start, requestComment="Review"),
            event("ApprovalDecisionRecorded", approvalRequestId=approval, reservationId=reservation,
                  approverId=approver, decision=decision, comment="Reviewed", decidedAt=end))

    add("UserAccessProjector",
        event("UserAccessGranted", userId=user, initialRole="Member", grantedAt=start),
        event("UserRoleGranted", userId=user, role="Admin", grantedAt=start),
        event("UserRoleRevoked", userId=user, role="Admin", revokedAt=start),
        event("UserAccessDeactivated", userId=user, reason="Leave", deactivatedAt=start),
        event("UserAccessReactivated", userId=user, reactivatedAt=end))
    identity = dict(userId=user, provider="test", externalId="acct")
    add("UserDirectoryProjector",
        event("UserRegistered", userId=user, displayName="Ada", email="ada@example.org", registeredAt=start),
        event("UserProfileUpdated", userId=user, displayName="A", email="ada@example.org", department="R&D"),
        event("ExternalIdentityLinked", **identity, linkedAt=start),
        event("ExternalIdentityUnlinked", **identity, unlinkedAt=end),
        event("UserDeactivated", userId=user, reason="Leave", deactivatedAt=start),
        event("UserReactivated", userId=user, reactivatedAt=end))

    # These registered equipment item/loan events have no dedicated projector in this guest.
    add("EquipmentTypeProjector",
        event("EquipmentTypeCreated", equipmentTypeId=equipment, name="Screen", description="HD",
              totalQuantity=4, maxPerReservation=2),
        event("EquipmentTypeUpdated", equipmentTypeId=equipment, name="画面", description="HD", maxPerReservation=1),
        event("EquipmentItemRegistered", equipmentItemId=item, equipmentTypeId=equipment,
              serialNumber="A1", notes=None, registeredAt=start),
        event("EquipmentReservationCreated", equipmentReservationId=booking, equipmentTypeId=equipment,
              quantity=1, roomReservationId=reservation, requesterId=user, startTime=start, endTime=end),
        event("EquipmentItemAssigned", equipmentReservationId=booking, equipmentItemId=item, assignedAt=start),
        event("EquipmentCheckedOut", equipmentReservationId=booking, equipmentItemId=item,
              checkedOutBy=user, checkedOutAt=start),
        event("EquipmentReturned", equipmentReservationId=booking, equipmentItemId=item,
              returnedBy=user, returnedAt=end, condition="OK"),
        event("EquipmentReservationCancelled", equipmentReservationId=booking, cancelledAt=end, reason="Closed"),
        event("EquipmentItemRetired", equipmentItemId=item, equipmentTypeId=equipment, retiredAt=end, reason="Replaced"))

    source = ROOT / "../../src/internalUsages/cs/SekibanWasm.Cs.Domain/DomainType.cs"
    if len(re.findall(r"\.EventTypes\.Register\s*\(", source.read_text())) != 36:
        raise ValueError("Review event registrations")
    registered = set(re.findall(r"builder\.EventTypes\.Register\(\s*nameof\((\w+)\)", source.read_text()))
    covered = {e["type"] for case in cases for e in case["events"]}
    if registered != covered or len(covered) != 36:
        raise ValueError(f"Review event fixture coverage: {sorted(registered ^ covered)}")
    return cases
