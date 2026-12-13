namespace tPoseidon.Core.Game.Tutorial;

public static class TutorialCourse
{
    public const int Finished = 0xFF;
    public const int FirstCounter = 1;
    public const int NoCourses = -1;
    public const int Before = 1;
    public const int Current = 2;
    public const int After = 3;
    public const int Done = 1;
    public const int FinishedCelebration = 10;
    public const int LastNumberedCourse = 5;
    public const int QuestBlocked = 5;
    public const int ClearFinished = 2;
    public const int MonsterQuestFinished = 7;

    public static int CounterOf(byte stored) => stored == 0 ? FirstCounter : stored;

    public static int Check(int counter, IReadOnlyList<int> courseIndexes)
    {
        ArgumentNullException.ThrowIfNull(courseIndexes);
        if (courseIndexes.Count < 1) return NoCourses;
        if (counter >= Finished) return Current;
        var first = courseIndexes[0];
        if (counter < first) return Before;
        if (courseIndexes[^1] < counter) return After;
        if (counter == first) return Current;
        return counter + 3 - first;
    }

    public static int SkippedAccept(int counter)
    {
        var next = counter + 1;
        return next > LastNumberedCourse ? Finished : next;
    }

    public static bool TextDue(IReadOnlyList<int> courseIndexes, int counter)
    {
        ArgumentNullException.ThrowIfNull(courseIndexes);
        return courseIndexes.Count > 0 && courseIndexes[^1] > 0 && courseIndexes[^1] <= counter;
    }

    public static (int Counter, bool Finishes) Advance(int counter)
    {
        var next = counter + 1;
        return next < Finished ? (next, false) : (Finished, true);
    }
}
