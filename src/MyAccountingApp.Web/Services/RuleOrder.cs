namespace MyAccountingApp.Web.Services;

/// <summary>
/// Moves one account rule one place up or down in the order of precedence (the first rule that matches wins).
/// </summary>
public static class RuleOrder
{
    /// <summary>
    /// Tells whether a rule can move in a direction.
    /// </summary>
    /// <param name="ids">The rules in their current order.</param>
    /// <param name="id">The rule to move.</param>
    /// <param name="offset">-1 to move it up (earlier, stronger), +1 to move it down.</param>
    /// <returns>False when the rule is not in the list or is already at that end.</returns>
    public static bool CanMove(IReadOnlyList<Guid> ids, Guid id, int offset)
    {
        int index = IndexOf(ids, id);
        int target = index + offset;
        return index >= 0 && target >= 0 && target < ids.Count;
    }

    /// <summary>
    /// Builds the order that results from moving a rule.
    /// </summary>
    /// <param name="ids">The rules in their current order.</param>
    /// <param name="id">The rule to move.</param>
    /// <param name="offset">-1 to move it up (earlier, stronger), +1 to move it down.</param>
    /// <returns>A new list with the rule swapped with its neighbour, or a copy of the list when it cannot move.</returns>
    public static IReadOnlyList<Guid> Move(IReadOnlyList<Guid> ids, Guid id, int offset)
    {
        List<Guid> result = new(ids);
        if (CanMove(ids, id, offset))
        {
            int index = IndexOf(ids, id);
            (result[index], result[index + offset]) = (result[index + offset], result[index]);
        }

        return result;
    }

    private static int IndexOf(IReadOnlyList<Guid> ids, Guid id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return i;
            }
        }

        return -1;
    }
}
