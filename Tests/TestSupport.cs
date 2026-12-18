static class TestSupport
{
    public static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }
    public static void Throws(Action action, string message)
    {
        bool threw = false;
        try { action(); } catch (Exception) { threw = true; }
        Check(threw, message);
    }
}
