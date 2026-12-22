/// <summary>Which loading tip shows: every tip once in a shuffled order, then a new shuffle, changing every SECONDS</summary>
public sealed class TipCycle
{
    public const float SECONDS = 4f;

    readonly int[] order;
    readonly System.Random random;
    int position;
    float timer;

    public TipCycle(int count, System.Random random)
    {
        this.random = random;
        order = new int[count < 1 ? 1 : count];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;
        Shuffle(-1);
    }

    public int Current { get { return order[position]; } }

    /// <summary>Advances by time passed; true when Current changed. A long frame moves on one tip, not several</summary>
    public bool Tick(float deltaSeconds)
    {
        if (order.Length < 2)
            return false;
        timer += deltaSeconds;
        if (timer < SECONDS)
            return false;
        timer = 0f;
        position++;
        if (position >= order.Length)
            Shuffle(order[order.Length - 1]);
        return true;
    }

    /// <summary>Fisher-Yates; a new pass never opens on the tip the last one ended on</summary>
    void Shuffle(int avoidFirst)
    {
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            int swap = order[i];
            order[i] = order[j];
            order[j] = swap;
        }
        if (order.Length > 1 && order[0] == avoidFirst)
        {
            int j = 1 + random.Next(order.Length - 1);
            order[0] = order[j];
            order[j] = avoidFirst;
        }
        position = 0;
    }
}
