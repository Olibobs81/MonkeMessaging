using System;
using System.Collections.Generic;

namespace MonkeMessaging;

public static class Extensions
{
    public static bool TryAdd<TKey, TValue>(this IDictionary<TKey, TValue> targetMap, TKey entryKey, TValue entryVal)
    {
        if (entryKey is null) throw new ArgumentNullException(nameof(entryKey));
        if (entryVal is null) throw new ArgumentNullException(nameof(entryVal));

        if (targetMap.ContainsKey(entryKey))
            return false;

        targetMap.Add(entryKey, entryVal);
        return true;
    }
}
