using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Assigns custom KAnim sprite packs (anim/assets/oniutils_solid_*/) to all 22 custom solid
    /// elements registered by SulfurChemistry, ChlorAlkali, CalciumCarbonate, and NitrogenChemistry:
    ///   - 20 crisp cutouts from SS.jpeg / SS2.jpeg
    ///   - 2 recolored vanilla calcium_0 piles for CalciumOxide (warm cream) and Gypsum (pale alabaster)
    /// Runs at Low priority in ElementLoader.Load Postfix after all element modules have registered.
    /// Natural tile shading stays on the vanilla SolidChlorine / Salt / Lime materials with matched tints.
    /// </summary>
    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class CustomSolidTexturesPatch
    {
        private struct SolidAnimBinding
        {
            public readonly SimHashes Hash;
            public readonly string AnimName;

            public SolidAnimBinding(SimHashes hash, string animName)
            {
                Hash = hash;
                AnimName = animName;
            }
        }

        private static readonly SolidAnimBinding[] Bindings =
        {
            // Sulfur chemistry (2 + 2 ices)
            new SolidAnimBinding(SulfurChemistryElements.SolidSulfurDioxideHash,     "oniutils_solid_solidsulfurdioxide_kanim"),
            new SolidAnimBinding(SulfurChemistryElements.SolidSulfurTrioxideHash,    "oniutils_solid_solidsulfurtrioxide_kanim"),
            new SolidAnimBinding(SulfurChemistryElements.SulfurousAcidIceHash,       "oniutils_solid_sulfurousacidice_kanim"),
            new SolidAnimBinding(SulfurChemistryElements.SulfuricAcidIceHash,        "oniutils_solid_sulfuricacidice_kanim"),

            // Chlor-alkali chemistry (4 + 3 ices)
            new SolidAnimBinding(ChlorAlkaliElements.SolidHydrogenChlorideHash,      "oniutils_solid_solidhydrogenchloride_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.SodiumHydroxideHash,            "oniutils_solid_sodiumhydroxide_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.SodiumSulfateHash,              "oniutils_solid_sodiumsulfate_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.SodiumSulfiteHash,              "oniutils_solid_sodiumsulfite_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.ChlorineIceHash,                "oniutils_solid_chlorineice_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.HydrochloricAcidIceHash,        "oniutils_solid_hydrochloricacidice_kanim"),
            new SolidAnimBinding(ChlorAlkaliElements.SodiumHydroxideIceHash,         "oniutils_solid_sodiumhydroxideice_kanim"),

            // Calcium / carbonate chemistry (5 + 1 ice; CaO & Gypsum use tinted vanilla lime piles)
            new SolidAnimBinding(CalciumCarbonateElements.CalciumOxideHash,          "oniutils_solid_calciumoxide_kanim"),
            new SolidAnimBinding(CalciumCarbonateElements.CalciumHydroxideHash,      "oniutils_solid_calciumhydroxide_kanim"),
            new SolidAnimBinding(CalciumCarbonateElements.SodiumCarbonateHash,       "oniutils_solid_sodiumcarbonate_kanim"),
            new SolidAnimBinding(CalciumCarbonateElements.CalciumChlorideHash,       "oniutils_solid_calciumchloride_kanim"),
            new SolidAnimBinding(CalciumCarbonateElements.GypsumHash,                "oniutils_solid_gypsum_kanim"),
            new SolidAnimBinding(CalciumCarbonateElements.SodiumCarbonateIceHash,    "oniutils_solid_sodiumcarbonateice_kanim"),

            // Nitrogen chemistry (5 solids / ices)
            new SolidAnimBinding(NitrogenChemistryElements.UreaHash,                 "oniutils_solid_urea_kanim"),
            new SolidAnimBinding(NitrogenChemistryElements.SolidAmmoniaHash,         "oniutils_solid_solidammonia_kanim"),
            new SolidAnimBinding(NitrogenChemistryElements.AmmoniaIceHash,           "oniutils_solid_ammoniaice_kanim"),
            new SolidAnimBinding(NitrogenChemistryElements.AmmoniumSulfateHash,      "oniutils_solid_ammoniumsulfate_kanim"),
            new SolidAnimBinding(NitrogenChemistryElements.AmmoniumChlorideHash,     "oniutils_solid_ammoniumchloride_kanim"),

            // Cyanide chemistry (NaCN recolored from NaOH; Solid HCN recolored from Solid HCl)
            new SolidAnimBinding(CyanideChemistryElements.SolidHydrogenCyanideHash, "oniutils_solid_solidhydrogencyanide_kanim"),
            new SolidAnimBinding(CyanideChemistryElements.SodiumCyanideHash,        "oniutils_solid_sodiumcyanide_kanim"),

            // Inert noble gas Argon (Solid Argon recolored from NaCN)
            new SolidAnimBinding(ArgonElements.SolidArgonHash,                      "oniutils_solid_solidargon_kanim"),

            // Wood ash (recolored ash-grey pile)
            new SolidAnimBinding(CalciumCarbonateElements.WoodAshHash,              "oniutils_solid_woodash_kanim"),

            // Lead-acid electrode (cutout from x.jpeg)
            new SolidAnimBinding(CalciumCarbonateElements.LeadAcidElectrodeHash,    "oniutils_solid_leadacidelectrode_kanim"),
        };

        [HarmonyPriority(Priority.Low)]
        public static void Postfix()
        {
            int applied = 0;
            int missing = 0;
            for (int i = 0; i < Bindings.Length; i++)
            {
                SolidAnimBinding b = Bindings[i];
                Element elem = ElementLoader.FindElementByHash(b.Hash);
                if (elem == null || elem.substance == null)
                {
                    missing++;
                    continue;
                }

                KAnimFile anim = Assets.GetAnim(b.AnimName);
                if (anim == null)
                {
                    Debug.LogWarning($"[Oni-Utils] CustomSolidTextures: KAnim '{b.AnimName}' not found, keeping fallback.");
                    missing++;
                    continue;
                }

                elem.substance.anim = anim;
                Traverse.Create(elem.substance).Field("anims").SetValue(new[] { anim });
                applied++;
            }

            // Align tile tints visually with recolored sprites.
            SetTileColor(CalciumCarbonateElements.CalciumOxideHash, new Color32(236, 228, 200, 255));
            SetTileColor(CalciumCarbonateElements.GypsumHash, new Color32(228, 224, 234, 255));
            SetTileColor(CyanideChemistryElements.SolidHydrogenCyanideHash, new Color32(164, 206, 238, 255));
            SetTileColor(CyanideChemistryElements.SodiumCyanideHash, new Color32(168, 206, 232, 255));
            SetTileColor(ArgonElements.SolidArgonHash, ArgonElements.SolidArgonColor);
            SetTileColor(CalciumCarbonateElements.WoodAshHash, CalciumCarbonateElements.WoodAshColor);
            SetTileColor(CalciumCarbonateElements.LeadAcidElectrodeHash, CalciumCarbonateElements.LeadAcidElectrodeColor);

            Debug.Log($"[Oni-Utils] CustomSolidTextures applied: {applied}/{Bindings.Length} (missing={missing}).");
        }

        private static void SetTileColor(SimHashes hash, Color32 color)
        {
            Element elem = ElementLoader.FindElementByHash(hash);
            if (elem == null || elem.substance == null) return;
            elem.substance.colour = color;
            elem.substance.uiColour = color;
            elem.substance.conduitColour = color;
        }
    }
}
