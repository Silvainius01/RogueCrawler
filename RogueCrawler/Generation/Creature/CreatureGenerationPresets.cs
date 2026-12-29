using System;
using System.Collections.Generic;
using System.Text;
using CommandEngine;
using static RogueCrawler.DungeonSettings;

namespace RogueCrawler
{
    class CreatureGenerationPresets
    {
        public static readonly Vector2Int NoviceSkillRange = new Vector2Int(0, 9); // 10%
        public static readonly Vector2Int ApprenticeSkillRange = new Vector2Int(10, 29); // 20%
        public static readonly Vector2Int AdeptSkillRange = new Vector2Int(30, 49); // 20%
        public static readonly Vector2Int ExpertSkillRange = new Vector2Int(50, 69); // 20%
        public static readonly Vector2Int MasterSkillRange = new Vector2Int(70, 89); // 20%
        public static readonly Vector2Int GrandmasterSkillRange = new Vector2Int(90, 100); // 10%
        public static readonly Vector2Int AnySkillRange = new Vector2Int(0, 100);
        public static Vector2Int GetBaseSkillRange(QualityLevel skillQuality)
            => GetBaseSkillRange(DungeonHelper.QualityToMastery(skillQuality));
        public static Vector2Int GetBaseSkillRange(MasteryLevel level)
        {
            switch (level)
            {
                case MasteryLevel.Novice: return NoviceSkillRange;
                case MasteryLevel.Apprentice: return ApprenticeSkillRange;
                case MasteryLevel.Adept: return AdeptSkillRange;
                case MasteryLevel.Expert: return ExpertSkillRange;
                case MasteryLevel.Master: return MasterSkillRange;
                case MasteryLevel.Grandmaster: return GrandmasterSkillRange;
            }
            return AnySkillRange;
        }

        public static CreatureGenerationParameters RandomCreature
        {
            get
            {
                // Each weapon type is equally likely, but unarmed is counted as one.
                // Therefore, we remove it to account for not having a weapon.
                int numWeapons = WeaponTypeManager.WeaponTypes.Keys.Count;
                float wr = (numWeapons - 1) / numWeapons;
                return new CreatureGenerationParameters(() => EnumExt<QualityLevel>.RandomValue)
                {
                    LevelRange = new Vector2Int(MinCreatureLevel, MaxCreatureLevel),
                    WeaponChance = wr,
                    ArmorChance = CommandEngine.Random.NextFloat(),

                };
            }
        }
        public static CreatureGenerationParameters GetLeveledCreature(int level)
        {
            return new CreatureGenerationParameters()
            {

            };
        }

        public static ItemArmorGenerationParameters DefaultCreatureArmorParams(CreatureGenerationParameters cParams)
        {
            var aParams = new ItemArmorGenerationParameters(cParams.ArmorQuality, cParams.QualityBias);
           
            return aParams;
        }
    }
}
