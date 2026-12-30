using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using CommandEngine;
using RogueCrawler;
using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Xml.Linq;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Collections.ObjectModel;
using System.Threading;
using System.Runtime.CompilerServices;

namespace RogueCrawler
{
    class CreatureStat
    {
        public float Value { get; private set; } = 1;
        public float MaxValue { get; private set; } = 1;
        public float Percent { get => Value / MaxValue; }
        public HashSet<AttributeType> LinkedAttributes { get; }

        Creature linkedCreature;
        Func<Creature, float> UpdateMaxValue { get; set; }

        public CreatureStat(Creature linkedCreature, Func<Creature, float> updateMaxValueFunc)
        {
            this.linkedCreature = linkedCreature;
            UpdateMaxValue = updateMaxValueFunc;
            LinkedAttributes = new HashSet<AttributeType>();
            Update();
        }
        public CreatureStat(Creature linkedCreature, Func<Creature, float> updateMaxValueFunc, params AttributeType[] linkedAttributes)
        {
            this.linkedCreature = linkedCreature;
            UpdateMaxValue = updateMaxValueFunc;
            LinkedAttributes = new HashSet<AttributeType>(linkedAttributes);
            Update();
        }

        public void Update()
        {
            float p = Percent;
            MaxValue = UpdateMaxValue(linkedCreature);
            Value = MaxValue * p;
        }

        public void SetValue(float amt) => Value = amt;
        public void AddValue(float amt) => Value = MathF.Max(0, MathF.Min(Value + amt, MaxValue));
        public void SetPercent(float percent) => Value = MaxValue * percent;
    }

    class Creature : IColorInspectable, IDungeonObject, ISerializable<SerializedCreature, Creature>
    {
        public int ID { get; set; }
        public string ObjectName { get; set; }
        public int Level { get; set; } = 1;

        public bool IsAlive => Health.Value > 0;

        public CreatureStat Health { get => Stats[0]; }
        public CreatureStat Fatigue { get => Stats[1]; }
        public CreatureStat Mana { get => Stats[2]; }
        public CreatureStat CombatSpeed { get => Stats[3]; }
        public CreatureStat CritChance { get => Stats[4]; }

        public DungeonRoom CurrentRoom { get; set; }
        public ItemWeapon PrimaryWeapon { get; set; }
        public ItemWeapon SecondaryWeapon { get; set; }
        public DungeonChest<IItem> Inventory { get; set; } = DungeonChestGenerator.GetEmptyChest();
        public CreatureArmorSlots Armor;

        public List<CreatureStat> Stats { get; private set; }
        public ReadOnlyDictionary<string, int> TypeResistances { get; private set; }
        public ReadOnlyDictionary<DamageCategory, int> CategoryResistances { get; private set; }
        public CrawlerAttributeSet BaseAttributes { get; private set; }
        public CrawlerAttributeSet Afflictions { get; private set; }
        public CreatureProficiencies Proficiencies { get; set; }

        private ItemWeapon UnarmedWeapon;
        private Dictionary<string, int> _typeResistances = new Dictionary<string, int>();
        private Dictionary<DamageCategory, int> _categoryResistances = new Dictionary<DamageCategory, int>();

        private int this[AttributeType attr] => GetAttribute(attr);

        public Creature()
        {
            var maxHealthFunc = (Creature c) =>
                DungeonHelper.CalcStatPoints(c, AttributeType.CON, AttributeType.STR, AttributeType.AGI);
            var maxFatigueFunc = (Creature c) =>
                DungeonHelper.CalcStatPoints(c, AttributeType.AGI, AttributeType.CON, AttributeType.WIL);
            var maxManaFunc = (Creature c) =>
                DungeonHelper.CalcStatPoints(c, AttributeType.WIL, AttributeType.INT, AttributeType.CHA);
            var combatSpeedFunc = (Creature c) => 1.0f + (
                (c[AttributeType.DEX] * 2f) +
                (c[AttributeType.CHA] / 2f) +
                +c[AttributeType.WIL]) / 10.0f;
            var critChanceFunc = (Creature c) =>
                (c[AttributeType.LCK] * 5f +
                c[AttributeType.INT] +
                c[AttributeType.DEX]) / 500f;

            Afflictions = new CrawlerAttributeSet(0);
            BaseAttributes = new CrawlerAttributeSet(0);
            Proficiencies = new CreatureProficiencies();

            Stats = new List<CreatureStat>()
            {
                new CreatureStat(this, maxHealthFunc, AttributeType.STR, AttributeType.CON, AttributeType.AGI),
                new CreatureStat(this, maxFatigueFunc, AttributeType.AGI, AttributeType.CON, AttributeType.WIL),
                new CreatureStat(this, maxManaFunc, AttributeType.INT, AttributeType.WIL, AttributeType.CHA),
                new CreatureStat(this, combatSpeedFunc, AttributeType.DEX, AttributeType.CHA, AttributeType.WIL),
                new CreatureStat(this, critChanceFunc, AttributeType.LCK, AttributeType.INT, AttributeType.DEX),
            };

            Armor = new CreatureArmorSlots();
            TypeResistances = new ReadOnlyDictionary<string, int>(_typeResistances);
            CategoryResistances = new ReadOnlyDictionary<DamageCategory, int>(_categoryResistances);
            UnarmedWeapon = DungeonGenerator.WeaponGenerator.GenerateUnarmed(this);
        }

        public int GetAttribute(AttributeType attr)
        {
            return BaseAttributes[attr] + Afflictions[attr];
        }
        public float GetAttributePercent(AttributeType attr)
        {
            float bAttr = BaseAttributes[attr] == 0 ? 1.0f : BaseAttributes[attr];
            return GetAttribute(attr) / bAttr;
        }

        public void HealAllStatsAndAfflictions()
        {
            Afflictions.SetAttributes(0);

            UpdateStats();
            foreach (var stat in Stats)
                stat.SetPercent(1);
        }

        public ItemWeapon GetCombatWeapon()
        {
            return PrimaryWeapon is not null
                ? PrimaryWeapon
                : UnarmedWeapon;
        }
        public float GetCombatDamage()
        {
            float damage = GetWeaponDamage(GetCombatWeapon());
            float fatigueMult = Fatigue.Percent + DungeonSettings.WeaponDamageFatigueInfluence;
            
            if(fatigueMult < 1f)
                damage *= fatigueMult;

            return damage;
        }
        public float GetWeaponDamage(ItemWeapon weapon)
        {
            float damage = weapon.GetWeaponDamage();

            if(CreatureSkillTypeManager.SkillData.TryGetValue(weapon.ObjectName, out var skillData))
            {
                float mSkill = 1 + CreatureSkillUtility.GetWeaponSkillBonus(skillData, Proficiencies);
                float mAttr = skillData.LinkedAttributes.Calculate(this);
                return damage * mSkill * mAttr;
            }

            float skillBonus = 1 + CreatureSkillUtility.GetWeaponSkillBonus(weapon, Proficiencies);
            float attrMult = Math.Min(1.0f,
                GetAttributePercent(weapon.MajorAttribute) * DungeonSettings.WeaponMajorAttributeDamageInfluence +
                GetAttributePercent(weapon.MinorAttribute) * DungeonSettings.WeaponMinorAttributeDamageInfluence);

            return damage * skillBonus * attrMult;
        }
        public DamageTypeData GetDamageType()
        {
            return GetCombatWeapon().DamageType;
        }

        public float GetCombatHitChance()
        {
            ItemWeapon weapon = GetCombatWeapon();

            float chance = 0.01f;
            chance *= Proficiencies.GetSkillLevel(weapon.WeaponType) / 2 + Proficiencies.GetSkillLevel(weapon.ObjectName);
            chance *= GetAttributePercent(weapon.MajorAttribute) + (GetAttributePercent(weapon.MinorAttribute) / 2);
            chance *= Fatigue.Percent + DungeonSettings.HitChanceFatigueInfluence;
            return chance;
        }
        public float GetCombatEvasion()
        {
            if(CreatureSkillTypeManager.SkillData.TryGetValue(DungeonConstants.CreatureSkillEvasion, out var skillData))
            {
                float mSkills = skillData.CalculateSkillInfluence(Proficiencies);
                float mCoverage = skillData.LinkedArmors.Calculate(this);
                float mAttrs = skillData.LinkedAttributes.Calculate(this);
                float mStats = skillData.LinkedStats.Calculate(this);
                float influence = skillData.CalculateInfluence(this);
                return mSkills * mCoverage * mAttrs * mStats;
            }

            float chance = 0.01f;
            chance *= (Proficiencies.GetSkillLevel(DungeonConstants.CreatureSkillEvasion) * 0.75f) + (Proficiencies.GetSkillLevel(DungeonConstants.ArmorClassUnarmored) * 0.25f);
            chance *= GetAttributePercent(AttributeType.DEX) + (GetAttributePercent(AttributeType.WIL) / 2);
            chance *= Fatigue.Percent + DungeonSettings.EvasionFatigueInfluence;
            return chance;
        }
        public float GetAttackFatigueCost()
        {
            ItemWeapon weapon = GetCombatWeapon();
            float attrDiv =
                GetAttributePercent(weapon.MajorAttribute) * 1.5f +
                GetAttributePercent(weapon.MinorAttribute) * 0.5f;
            return weapon.GetFatigueCost() / MathF.Max(attrDiv, 0.001f);
        }

        public bool CanEquipWeapon(ItemWeapon weapon)
        {
            return true;
        }

        public float GetArmorRating() => Armor.GetTotalArmorRating(this);
        public float GetArmorSlotRating(ArmorSlotType slot) => Armor.GetSlotArmorRating(slot, this);

        void UpdateStats()
        {
            foreach (var stat in Stats)
                stat.Update();
            UpdateUnarmedWeapon();
        }
        void UpdateStats(AttributeType attr)
        {
            foreach (var stat in Stats)
                if (stat.LinkedAttributes.Contains(attr))
                    stat.Update();
            UpdateUnarmedWeapon();
        }
        void UpdateUnarmedWeapon()
        {
        }

        public void AddAttributePoints(AttributeType attr, int amount)
        {
            BaseAttributes[attr] += amount;
            UpdateStats(attr);
        }
        public void AddAttributePoints(CrawlerAttributeSet attributes)
        {
            foreach (var kvp in attributes)
                BaseAttributes[kvp.Key] += kvp.Value;
            UpdateStats();
        }

        public void AddAffliction(AttributeType attr, int amount)
        {
            Afflictions[attr] += amount;
            UpdateStats(attr);
        }
        public void AddAffliction(CrawlerAttributeSet afflictions)
        {
            foreach (var kvp in afflictions)
                Afflictions[kvp.Key] += kvp.Value;
            UpdateStats();
        }

        public void AddTypeResistance(DamageTypeData damageType, int amount)
        {
            if (damageType.Category == DamageCategory.True)
                throw new ArgumentException("Cannot add resistance to the True damage type.");
            if (!damageType.Flags.HasFlag(DamageFlags.IsResistable))
                throw new ArgumentException($"CAnnot add resistance to Damage Type '{damageType.Name}' because it is not resistable.");

            if (!_typeResistances.ContainsKey(damageType.Name))
                _typeResistances.Add(damageType.Name, 0);
            int r = _typeResistances[damageType.Name] + amount;
            _typeResistances[damageType.Name] = r;
        }
        public void AddCategoryResistance(DamageTypeData damageType, int amount)
        {
            if (damageType.Category == DamageCategory.True)
                throw new ArgumentException("Cannot add resistance to the True damage type.");
            if (!damageType.Flags.HasFlag(DamageFlags.IsResistable))
                throw new ArgumentException($"CAnnot add resistance to Damage Type '{damageType.Category}' because it is not resistable.");

            if (!_categoryResistances.ContainsKey(damageType.Category))
                _categoryResistances.Add(damageType.Category, 0);
            int r = _categoryResistances[damageType.Category] + amount;
            _categoryResistances[damageType.Category] = r;
        }

        public void SetTypeResistance(DamageTypeData damageType, int amount)
        {
            if (damageType.Category == DamageCategory.True)
                throw new ArgumentException("Cannot set a resistance to the True damage type.");

            if (amount > 0 && damageType.Flags.HasFlag(DamageFlags.IsResistable))
                throw new ArgumentException("Damage Type '{damageType.Name}' cannot have a resistance above 0 because it is not resistable.");

            if (!_typeResistances.ContainsKey(damageType.Name))
                _typeResistances.Add(damageType.Name, amount);
            else _typeResistances[damageType.Name] = amount;
        }
        public void SetCategoryResistance(DamageTypeData damageType, int amount)
        {
            if (damageType.Category == DamageCategory.True)
                throw new ArgumentException("Cannot set a resistance to the True damage type.");

            if (amount > 0 && damageType.Flags.HasFlag(DamageFlags.IsResistable))
                throw new ArgumentException("Damage Type '{damageType.Category}' cannot have a resistance above 0 because it is not resistable.");

            if (!_categoryResistances.ContainsKey(damageType.Category))
                _categoryResistances.Add(damageType.Category, amount);
            else _categoryResistances[damageType.Category] = amount;
        }

        public int GetTypeResistance(string typeName)
        {
            if (_typeResistances.TryGetValue(typeName, out int r))
                return r;
            return 0;
        }
        public int GetCategoryResistance(DamageCategory category)
        {
            if (_categoryResistances.TryGetValue(category, out int r))
                return r;
            return 0;
        }
        public int GetDamageResistance(DamageTypeData damageType)
        {
            return GetTypeResistance(damageType.Name) + GetCategoryResistance(damageType.Category);
        }

        public virtual string BriefString()
        {
            StringBuilder builder = new StringBuilder(128);
            builder.Append($"[{ID}] {ObjectName} ({Level})");
            builder.Append($" | HP: {Health.Value.ToString("n1")}");
            builder.Append($" | AR: {GetArmorRating().ToString("n1")}");
            builder.Append($" | DMG: {GetCombatDamage().ToString("n1")}");
            builder.Append($" | SPD: {CombatSpeed.Value.ToString("n1")}");
            GetCombatEvasion();
            return builder.ToString();
        }
        public virtual string InspectString(string prefix, int tabCount)
        {
            SmartStringBuilder builder = new SmartStringBuilder(DungeonSettings.TabString); ;

            if (prefix == string.Empty)
                prefix = $"[{ID}] {ObjectName} (Lv.{Level}):";

            builder.Append(tabCount, prefix);

            tabCount++;
            builder.NewlineAppend(tabCount, $"HP: {Health.Value.ToString("n1")}");
            builder.NewlineAppend(tabCount, $"DMG: {GetCombatDamage().ToString("n1")}");
            builder.NewlineAppend(tabCount, $"Weapon:");
            builder.NewlineAppend(tabCount + 1, PrimaryWeapon.BriefString());
            builder.NewlineAppend(tabCount, "Armor: ");
            builder.NewlineAppend(tabCount + 1, Armor.BriefString());
            --tabCount;

            return builder.ToString();
        }
        public virtual string DebugString(string prefix, int tabCount)
        {
            SmartStringBuilder builder = new SmartStringBuilder(DungeonSettings.TabString); ;

            if (prefix == string.Empty)
                prefix = $"Creature Stats for {ObjectName}:";

            builder.Append(tabCount, prefix);
            tabCount++;
            builder.NewlineAppend(tabCount, $"ID: {ID}");
            builder.NewlineAppend(tabCount, $"HP: {Health.Value.ToString("n1")}/{Health.MaxValue.ToString("n1")}");
            builder.NewlineAppend(tabCount, $"Level: {Level}");
            builder.NewlineAppend(tabCount, $"Damage: {GetCombatDamage()}");
            builder.NewlineAppend(PrimaryWeapon.DebugString($"Weapon Stats:", tabCount));
            builder.NewlineAppend(BaseAttributes.DebugString("Atributes:", tabCount));
            builder.NewlineAppend(Proficiencies.DebugString("Skills:", tabCount));
            builder.NewlineAppend(Armor.DebugString("Armor:", tabCount));

            return builder.ToString();
        }
        public override string ToString()
        {
            return $"[{ID}] {ObjectName}";
        }

        public virtual SerializedCreature GetSerializable()
        {
            return new SerializedCreature(this);
        }

        public ColorStringBuilder BriefColor(ConsoleColor initialColor = ConsoleColor.Gray)
        {
            throw new NotImplementedException();
        }
        public ColorStringBuilder InspectColor(string prefix, int tabCount, ConsoleColor initialColor = ConsoleColor.Gray)
        {
            throw new NotImplementedException();
        }
        public ColorStringBuilder DebugColor(string prefix, int tabCount, ConsoleColor initialColor = ConsoleColor.Gray)
        {
            throw new NotImplementedException();
        }

        #region Overloads
        public static bool operator ==(Creature a, Creature b) => a.ID == b.ID;
        public static bool operator !=(Creature a, Creature b) => a.ID != b.ID;
        #endregion
    }

    class SerializedCreature : ISerialized<Creature>
    {
        public string Name { get; set; }
        public int Level { get; set; }
        public List<float> CurrentStats { get; set; }
        public SerializedWeapon PrimaryWeapon { get; set; }
        public SerializedArmorSlots ArmorSlots { get; set; }
        public SerializedAttributes Attributes { get; set; }
        public SerializedAttributes Afflictions { get; set; }
        public SerializedProfeciencies Profeciencies { get; set; }
        public Dictionary<Type, List<object>> InventoryItems { get; set; } = new Dictionary<Type, List<object>>();

        public SerializedCreature() { }
        public SerializedCreature(Creature c)
        {
            Name = c.ObjectName;
            Level = c.Level;
            CurrentStats = new List<float>(c.Stats.Count);
            PrimaryWeapon = (SerializedWeapon)c.PrimaryWeapon.GetSerializable();
            Attributes = c.BaseAttributes.GetSerializable();
            Afflictions = c.Afflictions.GetSerializable();
            Profeciencies = c.Proficiencies.GetSerializable();
            ArmorSlots = c.Armor.GetSerializable();

            for (int i = 0; i < c.Stats.Count; ++i)
                CurrentStats.Add(c.Stats[i].Value);

            foreach (var kvp in c.Inventory.Items)
            {
                var item = kvp.Value.Item;
                SerializedItem sItem = item.GetSerializable();
                Type tItem = sItem.GetType();
                sItem.Count = kvp.Value.Count;

                if (!InventoryItems.ContainsKey(tItem))
                    InventoryItems.Add(tItem, new List<object>());
                InventoryItems[tItem].Add(sItem);
            }
        }

        public virtual Creature GetDeserialized()
        {
            Creature c = new Creature();
            DeserializeCreatureInto(c);
            return c;
        }
        protected void DeserializeCreatureInto(Creature c)
        {
            var serializer = JsonSerializer.CreateDefault();

            c.ObjectName = Name;
            c.Level = Level;
            c.PrimaryWeapon = DungeonGenerator.WeaponGenerator.FromSerialized(PrimaryWeapon);
            c.Armor = ArmorSlots.GetDeserialized();
            c.AddAttributePoints(Attributes.GetDeserialized());
            c.AddAffliction(Afflictions.GetDeserialized());
            c.Proficiencies = Profeciencies.GetDeserialized();

            for (int i = 0; i < c.Stats.Count; ++i)
            {
                if (i < CurrentStats.Count)
                    c.Stats[i].SetValue(CurrentStats[i]);
                else c.Stats[i].SetPercent(1.0f);
            }

            foreach (var kvp in InventoryItems)
            {
                Type type = kvp.Key;
                foreach (JObject obj in kvp.Value)
                {
                    SerializedItem converted = (SerializedItem)serializer.Deserialize(new JTokenReader(obj), type);
                    c.Inventory.AddItem(converted.GetDeserialized());
                }
            }
        }
    }
}
