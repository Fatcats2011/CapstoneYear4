using Unity.Netcode;
using UnityEngine;

/// <summary>
/// What an order change does (OrderChange)
/// </summary>
public enum OrderChangeKind : byte { Spawn, Pickup, Deliver, Drop, Erase, EraseGold, Steal, SpawnLode, Nugget, NuggetTaken }

/// <summary>
/// One change to an order, as it travels online. The host makes it, and every client replays it through the same game
/// code (OnlineOrders). Orders go by their key (OrderBook), players by their seat
/// </summary>
public struct OrderChange : INetworkSerializable
{
    public OrderChangeKind Kind;
    /// <summary>The order's key (OrderBook.NONE when none)</summary>
    public int Order;
    /// <summary>Pickup, Deliver, Drop: the player's seat. Steal: the thief's. -1 otherwise</summary>
    public int Seat;
    /// <summary>Steal: the victim's seat; -1 otherwise</summary>
    public int Seat2;
    /// <summary>Spawn: the order joins the order manager's active orders (InitOrder's shouldAdd). Drop: the player spins out.
    /// Steal: it counts twice (Gold Rush's rush hour, decided by the host)</summary>
    public bool Flag;
    /// <summary>Drop: the order in the second slot (OrderBook.NONE when it's empty)</summary>
    public int Order2;
    /// <summary>Drop: where the first order lands. SpawnLode: its pickup</summary>
    public Vector3 Spot;
    /// <summary>Drop: how high the first order flies first</summary>
    public float Height;
    /// <summary>Drop: where the second order lands. SpawnLode: its drop-off</summary>
    public Vector3 Spot2;
    /// <summary>Drop: how high the second order flies first</summary>
    public float Height2;

    /// <summary>The order appears at its pickup</summary>
    public static OrderChange Spawn(int order, bool addToActive)
    {
        return new OrderChange { Kind = OrderChangeKind.Spawn, Order = order, Seat = -1, Seat2 = -1, Flag = addToActive };
    }

    /// <summary>The order appears as Gold Rush's Mother Lode at a pickup (Spot), to be delivered to a drop-off (Spot2): the host's picks</summary>
    public static OrderChange SpawnLode(int order, bool addToActive, Vector3 pickup, Vector3 dropoff)
    {
        return new OrderChange { Kind = OrderChangeKind.SpawnLode, Order = order, Seat = -1, Seat2 = -1, Flag = addToActive, Spot = pickup, Spot2 = dropoff };
    }

    /// <summary>The Mother Lode's carrier (their seat) spills a nugget here. Order is the nugget's id, not an order's key</summary>
    public static OrderChange Nugget(int id, Vector3 spot, int seat)
    {
        return new OrderChange { Kind = OrderChangeKind.Nugget, Order = id, Seat = seat, Seat2 = -1, Spot = spot };
    }

    /// <summary>A player (their seat) takes a nugget. Order is the nugget's id, not an order's key</summary>
    public static OrderChange NuggetTaken(int id, int seat)
    {
        return new OrderChange { Kind = OrderChangeKind.NuggetTaken, Order = id, Seat = seat, Seat2 = -1 };
    }

    /// <summary>A player picks the order up</summary>
    public static OrderChange Pickup(int order, int seat)
    {
        return new OrderChange { Kind = OrderChangeKind.Pickup, Order = order, Seat = seat, Seat2 = -1 };
    }

    /// <summary>A player delivers the order</summary>
    public static OrderChange Deliver(int order, int seat)
    {
        return new OrderChange { Kind = OrderChangeKind.Deliver, Order = order, Seat = seat, Seat2 = -1 };
    }

    /// <summary>A player drops what they hold: each order flies up and lands on its spot</summary>
    public static OrderChange Drop(int seat, int order1, Vector3 spot1, float height1, int order2, Vector3 spot2, float height2, bool spinOut)
    {
        return new OrderChange
        {
            Kind = OrderChangeKind.Drop, Seat = seat, Seat2 = -1, Flag = spinOut,
            Order = order1, Spot = spot1, Height = height1,
            Order2 = order2, Spot2 = spot2, Height2 = height2
        };
    }

    /// <summary>The order goes back to the pool</summary>
    public static OrderChange Erase(int order)
    {
        return new OrderChange { Kind = OrderChangeKind.Erase, Order = order, Seat = -1, Seat2 = -1 };
    }

    /// <summary>The golden order goes without being delivered</summary>
    public static OrderChange EraseGold(int order)
    {
        return new OrderChange { Kind = OrderChangeKind.EraseGold, Order = order, Seat = -1, Seat2 = -1 };
    }

    /// <summary>A player steals the order from another: it moves from the victim's scooter to the thief's</summary>
    public static OrderChange Steal(int order, int thief, int victim, bool countsTwice = false)
    {
        return new OrderChange { Kind = OrderChangeKind.Steal, Order = order, Seat = thief, Seat2 = victim, Flag = countsTwice };
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Kind);
        serializer.SerializeValue(ref Order);
        serializer.SerializeValue(ref Seat);
        serializer.SerializeValue(ref Seat2);
        serializer.SerializeValue(ref Flag);
        serializer.SerializeValue(ref Order2);
        serializer.SerializeValue(ref Spot);
        serializer.SerializeValue(ref Height);
        serializer.SerializeValue(ref Spot2);
        serializer.SerializeValue(ref Height2);
    }

    public override string ToString()
    {
        switch (Kind)
        {
            case OrderChangeKind.Spawn:
                return Kind + " " + Order + (Flag ? " (active)" : "");
            case OrderChangeKind.SpawnLode:
                return Kind + " " + Order + (Flag ? " (active)" : "") + " from " + Spot + " to " + Spot2;
            case OrderChangeKind.Pickup:
            case OrderChangeKind.Deliver:
                return Kind + " " + Order + " seat " + Seat;
            case OrderChangeKind.Steal:
                return "Steal " + Order + " seat " + Seat + " from seat " + Seat2 + (Flag ? " (counts twice)" : "");
            case OrderChangeKind.Drop:
                return "Drop seat " + Seat + ": " + Order + " at " + Spot + " from " + Height + ", " + Order2 + " at " + Spot2 + " from " + Height2
                    + (Flag ? ", spins out" : "");
            default:
                return Kind + " " + Order;
        }
    }
}
