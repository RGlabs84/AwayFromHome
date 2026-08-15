using System;

namespace AwayFromHome.Compat
{
    // AZUMATT'S PET PANTRY - "Azumatt.PetPantry". THIS USED TO BE A COMPATIBILITY SHIM. IT IS NOW A
    // CONFLICT WARNING, and the change is deliberate.
    //
    // Through this mod's pre-release builds, Pet Pantry was its recommended pairing and the reasoning was
    // sound at the time: Valheim only advances taming while an animal is FED, Away From Home could hold a pen open
    // with nobody there but could not keep the trough full, and Pet Pantry fed hungry tames out of a
    // nearby chest. Two mods, one working feature.
    //
    // 1.0.0 ships the Keeper Stone as a six-slot feeder, so that gap is closed in-house. Away From
    // Home no longer needs a second mod to finish the job, and the pairing stops being complementary
    // and starts being duplicative: BOTH would now feed the same animals from different stores.
    // Nothing explodes - Valheim is perfectly happy to have an animal fed twice - but food is consumed
    // out of two places for one feeding's worth of effect, which is a silent drain on a player's
    // stores and exactly the kind of thing that gets reported as "the feeder is eating my food".
    //
    // So: this class no longer smooths anything over. It detects, it says plainly what will happen, and
    // it leaves the choice with the player, because both mods are theirs to install and neither of us
    // gets to overrule that. What it will NOT do is patch, disable, or degrade Pet Pantry. Sabotaging
    // another author's mod to win an argument about which feeder is better is not something this stable
    // does, and a player who prefers Pet Pantry's chest-based feeding can simply leave the Keeper
    // Stone's slots empty and lose nothing.
    //
    // WORTH KEEPING FROM THE OLD SHIM, because the new feeder is built on it. Tameable.TamingUpdate
    // reads, in this exact order:
    //
    //     if (!m_nview.IsValid() || !m_nview.IsOwner()) return;
    //     if (IsTamed()) return;
    //     if (IsHungry()) return;
    //     if (m_monsterAI == null || m_monsterAI.IsAlerted()) return;
    //
    // Three facts fall out of that ordering and all three matter to KeeperFeeder:
    //   1. TamingUpdate is driven by an InvokeRepeating from Tameable.Awake, so it needs no player -
    //      only an OWNER. Supplying that owner at an unattended site is precisely what OwnershipClaim
    //      does, which is why any of this works while you are a kilometre away.
    //   2. The hunger check runs BEFORE the alerted check, so a startled animal still gets fed.
    //   3. Taming does not advance at all on a hungry animal, so a feeder is not a convenience on top
    //      of unattended taming - it is the thing that makes unattended taming finish.
    //
    // And one hard-won rule that outlived the shim: NEVER call Tameable.IsHungry() from diagnostics.
    // With Pet Pantry installed it is a patched hook with side effects - its postfix consumes food -
    // so merely writing a debug line would feed the animals. SiteTelemetry reimplements the arithmetic
    // from the ZDO instead. That trap is the reason this file still exists at all rather than being
    // deleted outright: the moment a future reader wonders "why not just ask IsHungry?", the answer
    // needs to be somewhere they will find it.
    public static class PetPantryConflict
    {
        private const string PluginGuid = "Azumatt.PetPantry";

        private static bool _probed;
        private static bool _isInstalled;

        public static bool IsInstalled => _isInstalled;

        // MUST NOT be called from Plugin.Awake. BepInEx instantiates plugins one at a time and adds each
        // to Chainloader.PluginInfos as it goes, so during our own Awake a mod that sorts after us is not
        // in the dictionary yet and probes as absent. This cost a playtest on a sibling mod. ZNet.Start is
        // the earliest point where every plugin is guaranteed present.
        public static void EnsureProbed()
        {
            if (_probed) return;
            _probed = true;

            try
            {
                // Matched IGNORING CASE - Chainloader.PluginInfos is ordinal/case-sensitive, so a plugin
                // that re-cases its own GUID between releases silently stops being detected. See
                // PluginLookup.
                _isInstalled = PluginLookup.IsLoaded(PluginGuid);

                // Only the conflicting branch speaks now. The old shim logged on BOTH branches on the
                // principle that a silent detection is indistinguishable from a broken one - right for a
                // pairing the player was being asked to rely on, wrong for this, where the overwhelmingly
                // common case is "not installed" and a line about a mod you do not have is just noise.
                if (_isInstalled)
                {
                    Plugin.Log.LogWarning(
                        "AwayFromHome: Pet Pantry is installed, and the Keeper Stone feeds animals itself. " +
                        "Both will now feed the same tames from different stores - nothing breaks, but food is consumed " +
                        "out of two places for one feeding's worth of effect. Pick one: leave the Keeper Stone's slots " +
                        "empty to keep using Pet Pantry's chests, or remove Pet Pantry and stock the stone instead.");
                }
            }
            catch (Exception ex)
            {
                _isInstalled = false;
                Plugin.Log.LogWarning($"AwayFromHome: could not check for Pet Pantry (assuming it is absent, nothing breaks either way). Reason: {ex}");
            }
        }
    }
}
