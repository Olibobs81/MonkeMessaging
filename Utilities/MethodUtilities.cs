using System;
using UnityEngine;

namespace MonkeMessaging.Utilities;

public static class MethodUtilities
{
    public static bool Attempt(Action safeCall)
    {
        try
        {
            safeCall();
        }
        catch (Exception runErr)
        {
            Debug.LogError(runErr);
            return false;
        }

        return true;
    }
}
