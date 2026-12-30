using System;

namespace PiPDisabler
{
    /// <summary>
    /// Looks up a class by its full name. AccessTools.TypeByName lists every class of every loaded mod when the class does not
    /// exist, which stopped the game for about 0.15 s right after a raid began. This asks each assembly for the one name.
    /// </summary>
    internal static class ClassFinder
    {
        internal static Type Find(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                var type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }
    }
}
