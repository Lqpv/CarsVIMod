// CarsVIMod-Gauge.exe: the mod's display in the game (the gauge, the in-game menu, the performance panel, the notes).
// CarsVIMod.dll starts it with the game and it closes itself when the game does; it is not started by hand.
//   CarsVIMod-Gauge.exe <readings file> <game's process id> [<the mod's version, for the update note>]
//   CarsVIMod-Gauge.exe --demo : made-up readings, without the game.
// Copyright (c) 2026 Lqpv, see LICENSE.

using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("CarsVIMod Gauge")]
[assembly: AssemblyProduct("CarsVIMod")]
[assembly: AssemblyCompany("Lqpv")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Lqpv")]
[assembly: AssemblyDescription("CarsVIMod: the gauge and the menu shown in the game. By Lqpv")]

namespace Manual6
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--demo") { Application.Run(new Overlay("", 0, 0, true, "")); return; }
            int pid;
            if (args.Length < 2 || !int.TryParse(args[1], out pid) || pid <= 0) return;
            try { using (System.Diagnostics.Process.GetProcessById(pid)) { } } catch { return; }
            Application.Run(new Overlay(args[0], pid, 0, false, args.Length > 2 ? args[2] : ""));
        }
    }
}
