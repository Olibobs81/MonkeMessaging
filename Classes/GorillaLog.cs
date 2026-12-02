using System;
using System.IO;
using UnityEngine;

namespace MonkeMessaging.Classes;

public class GorillaLog
{
    private readonly StreamWriter _logStream;

    public const string Divider = "======================================================";

    public void Write(string logMsg, string lineEnd)
    {
        var formattedLine = $"{logMsg}{lineEnd}";
        _logStream.Write(formattedLine);
        Debug.Log(formattedLine);
    }

    public void WriteLine(string logMsg)
    {
        Write($"[{Time.deltaTime}]: {logMsg}", "\n");
    }

    public void WriteException(Exception caughtErr)
    {
        WriteLine($"{Divider}\nAn exception occured!");
        WriteLine($"  Message:   {caughtErr.Message}");
        WriteLine($"  Source:    {caughtErr.Source}");
        WriteLine("  Stack:");
        WriteLine(caughtErr.StackTrace.Replace("\n", "\n\t").Trim().RemoveEnd("\n"));
        WriteLine(Divider);
    }

    public void Write(Exception caughtErr)
    {
        WriteException(caughtErr);
    }

    public void WriteLine(Exception caughtErr)
    {
        WriteException(caughtErr);
    }

    public void Dispose()
    {
        _logStream.Dispose();
    }

    public GorillaLog()
    {
        var modFolder = Path.Combine(Application.persistentDataPath, Constants.Name);
        Directory.CreateDirectory(modFolder);

        _logStream = new StreamWriter(Path.Combine(modFolder, "Latest.log"));
        _logStream.AutoFlush = true;
    }
}
