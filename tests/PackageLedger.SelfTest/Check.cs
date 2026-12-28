namespace PackageLedger.SelfTest;

/// <summary>テスト用の最小限の検証関数。失敗したら例外にする。</summary>
internal static class Check
{
    public static void equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"期待値: {expected} / 実際: {actual}");
        }
    }

    public static void sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        equal(string.Join("\n", expected), string.Join("\n", actual));
    }

    public static void isTrue(bool condition, string description)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"成り立ちません: {description}");
        }
    }

    public static TException throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException exception)
        {
            return exception;
        }
        throw new InvalidOperationException($"{typeof(TException).Name} が発生しませんでした。");
    }
}
