using System;
using UnityEngine;

namespace AwayFromHome
{
    // The Keeper Stone's runes breathe: a slow rise and dip rather than a steady glow or a blink. It is
    // the only outward sign the thing is doing anything at all - the whole mod's output is invisible by
    // design - so the pulse is deliberately unhurried, closer to something asleep than to a status LED.
    //
    // Driven on the material's OWN emission property, on the donor's vanilla Valheim shader. Nothing
    // here introduces a shader or a light: a real Light component on a piece a player can spam would
    // cost far more than it is worth, and Valheim's own shader already fogs and tonemaps emission
    // correctly, which a bolted-on light would not.
    [DisallowMultipleComponent]
    public class RuneGlow : MonoBehaviour
    {
        // Slow on purpose. A full breath every ~7 seconds reads as alive at a glance without pulling the
        // eye away from anything else in the scene.
        private const float PeriodSeconds = 7f;

        // Only ever used WITH a mask - see Awake, which switches the whole component off without one.
        // A masked pulse can afford to be bright precisely because it only lights the rune cuts and cap
        // edges rather than the entire model.
        private const float MaskedMin = 0.20f, MaskedMax = 0.85f;

        private float _minIntensity = MaskedMin;
        private float _maxIntensity = MaskedMax;

        // Light blue, matching the tint baked into the albedo. Kept slightly brighter and cooler than
        // the base so the runes read AS runes rather than as a general sheen on the caps.
        private static readonly Color RuneColour = new Color(0.45f, 0.75f, 1.0f, 1f);

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");

        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private int _propId = -1;
        private float _phase;

        private void Awake()
        {
            try
            {
                _renderer = GetComponentInChildren<Renderer>(true);
                if (_renderer == null) { enabled = false; return; }

                Material m = _renderer.sharedMaterial;
                if (m == null) { enabled = false; return; }

                // Valheim's shaders are not consistent about which name they use, and setting a property
                // the shader does not declare is a silent no-op that would leave the runes dead.
                if (m.HasProperty(EmissionColorId)) _propId = EmissionColorId;
                else if (m.HasProperty(EmissiveColorId)) _propId = EmissiveColorId;
                else { enabled = false; return; }

                // Read off the material rather than being told: whatever the bundle happened to ship is
                // already bound by the time this runs, so this stays correct with no extra plumbing if a
                // regenerated asset gains or loses its mask.
                bool masked = m.HasProperty("_EmissionMap") && m.GetTexture("_EmissionMap") != null;

                // NO MASK, NO GLOW. An emission colour with no mask behind it is not "runes pulsing" -
                // it is the entire model lit uniformly, which in world reads as a stone made of blue
                // light rather than a stone with glowing runes cut into it. Dimming it only made a paler
                // blue. Since the generated emissive map is empty (see ShipEmissive), the effect this
                // component exists to produce is not achievable, and doing nothing is the correct
                // outcome - the mushroom keeps its own colour.
                //
                // Not deleted, because the moment a real mask ships this becomes right again on its own.
                if (!masked)
                {
                    // Actively clear it: the donor's material may carry emission of its own, and
                    // inheriting a sign's glow would be its own small mystery later.
                    var clear = new MaterialPropertyBlock();
                    _renderer.GetPropertyBlock(clear);
                    clear.SetColor(_propId, Color.black);
                    _renderer.SetPropertyBlock(clear);

                    Plugin.Log.LogInfo("AwayFromHome: no emissive mask on the Keeper Stone, so the rune pulse is off - an unmasked glow would light the whole model instead of the runes.");
                    enabled = false;
                    return;
                }

                m.EnableKeyword("_EMISSION");
                _minIntensity = MaskedMin;
                _maxIntensity = MaskedMax;

                // A property block instead of touching the material: every Keeper Stone on the server
                // shares one material, and writing to it directly would make them all pulse in lockstep
                // AND leak an instanced material per piece.
                _block = new MaterialPropertyBlock();

                // Offset each stone so a row of them shimmers rather than flashing as one. Derived from
                // position, not Random, so it is stable across a reload and identical on every client.
                Vector3 p = transform.position;
                _phase = Mathf.Abs(p.x * 0.37f + p.z * 0.61f) % PeriodSeconds;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: rune glow setup failed (non-fatal, the stone just will not pulse). Reason: {ex}");
                enabled = false;
            }
        }

        private void Update()
        {
            if (_renderer == null || _block == null) return;
            try
            {
                // Sine gives a smooth dip with no hard edge at either end, which a triangle wave or a
                // PingPong would not.
                float t = (Time.time + _phase) * (Mathf.PI * 2f / PeriodSeconds);
                float k = (Mathf.Sin(t) + 1f) * 0.5f;
                float intensity = Mathf.Lerp(_minIntensity, _maxIntensity, k);

                _renderer.GetPropertyBlock(_block);
                _block.SetColor(_propId, RuneColour * intensity);
                _renderer.SetPropertyBlock(_block);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: rune glow update failed (non-fatal, disabling it). Reason: {ex}");
                enabled = false;
            }
        }
    }
}
