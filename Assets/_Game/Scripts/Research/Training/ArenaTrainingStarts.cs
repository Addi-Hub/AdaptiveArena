using System;

public sealed class ArenaTrainingStart
{
    public float x0, y0, x1, y1;
}

public static class ArenaTrainingStarts
{
    public static ArenaTrainingStart Varied(int arenaSeed, int episode, float cx, float cy,
        float extentX, float extentY, float separation, float side)
    {
        if (episode < 0 || extentX <= 1.1f || extentY <= 1.1f || separation <= 0f)
            throw new ArgumentException("Invalid varied-angle start bounds.");
        var random = new Random(unchecked(arenaSeed + episode * 104729 + 15485863));
        double angle = random.NextDouble() * 2.0 * Math.PI;
        float dx = (float)Math.Cos(angle) * separation * .5f * side;
        float dy = (float)Math.Sin(angle) * separation * .5f * side;
        float roomX = extentX - 1.1f - Math.Abs(dx), roomY = extentY - 1.1f - Math.Abs(dy);
        if (roomX < 0f || roomY < 0f) throw new ArgumentException("Separation does not fit arena.");
        float x = cx + ((float)random.NextDouble() * 2f - 1f) * roomX;
        float y = cy + ((float)random.NextDouble() * 2f - 1f) * roomY;
        return new ArenaTrainingStart { x0 = x + dx, y0 = y + dy, x1 = x - dx, y1 = y - dy };
    }
}
