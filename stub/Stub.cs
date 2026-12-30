// Compile-time stand-in for Anchor Chain / Keel: only the two public names a mod needs. Never shipped.
using System;
namespace AnchorChain
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
    public class ACPlugin : Attribute
    {
        public ACPlugin(string guid, string name, string version, string[] before = null, string[] after = null) { }
    }
    public interface IAnchorChainMod { void TriggerEntryPoint(); }
}
