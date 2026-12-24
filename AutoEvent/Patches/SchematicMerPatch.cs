using System;
using System.Diagnostics;
using AutoEvent.ApiFeatures;
using HarmonyLib;

namespace AutoEvent.Patches;

[HarmonyPatch(typeof(MER.MER), nameof(MER.MER.SchematicsDir), MethodType.Getter)]
public class SchematicMerPatch
{
    public static bool Prefix(ref string __result)
    {
        if (AutoEvent.Singleton is null)
            return true;

        StackFrame[] frames = new StackTrace().GetFrames();
        if (frames is null)
            return true;

        foreach (StackFrame frame in frames)
        {
            Type declaringType = frame.GetMethod()?.DeclaringType;
            if (declaringType is null || declaringType == typeof(SchematicMerPatch))
                continue;

            if (!declaringType.Assembly.GetName().Name.Contains("AutoEvent"))
                continue;
            __result = SchematicManager.SchematicsPath;
            return false;
        }

        return true;
    }
}