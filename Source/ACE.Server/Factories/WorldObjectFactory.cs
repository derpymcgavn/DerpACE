using System;
using System.Collections.Generic;
using System.Linq;

using log4net;

using ACE.Common.Extensions;
using ACE.Database;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Models;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;

using Biota = ACE.Database.Models.Shard.Biota;
using LandblockInstance = ACE.Database.Models.World.LandblockInstance;

namespace ACE.Server.Factories
{
    public static class WorldObjectFactory
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>
        /// A new biota be created taking all of its values from weenie.
        /// </summary>
        public static WorldObject CreateWorldObject(Weenie weenie, ObjectGuid guid)
        {
            if (weenie == null)
                return null;

            // Foci must be real Container instances for pack slots + put-in-container actions.
            if (weenie.WeenieClassId == 15268 || weenie.WeenieClassId == 15269 || weenie.WeenieClassId == 15270 || weenie.WeenieClassId == 15271 || weenie.WeenieClassId == 43173)
                return new Container(weenie, guid);

            if (weenie.WeenieClassId == RallyBannerItem.DefaultWeenieClassId || weenie.WeenieClassId == DerpACEConfig.RallyBannerItemWcid)
                return new RallyBannerItem(weenie, guid);

            if (weenie.WeenieClassId == RallyBannerDeployed.DefaultWeenieClassId || weenie.WeenieClassId == DerpACEConfig.RallyBannerVisualWcid)
                return new RallyBannerDeployed(weenie, guid);

            if (weenie.WeenieClassId == NomadRunePouch.NomadRunePouchWeenieClassId)
                return new NomadRunePouch(weenie, guid);
            if (PathwardenRobeWcids.Contains(weenie.WeenieClassId))
            {
                var robe = new Clothing(weenie, guid);
                TryOpenPathwardenRobeFeet(robe);
                return robe;
            }

            // Only explicit registered Generic WCIDs gain mount-device behavior.
            // Existing special WCIDs above and all other native object types keep their handlers.
            if (weenie.WeenieType == WeenieType.Generic && MountManager.TryGetDevice(weenie.WeenieClassId, out _))
                return new MountDevice(weenie, guid);

            var objWeenieType = weenie.WeenieType;

            switch (objWeenieType)
            {
                case WeenieType.Undef:
                    log.Warn($"CreateWorldObject: {weenie.GetName()} (0x{guid}:{weenie.WeenieClassId}) - WeenieType is Undef, Object cannot be created.");
                    return null;
                case WeenieType.LifeStone:
                    return new Lifestone(weenie, guid);
                case WeenieType.Door:
                    return new Door(weenie, guid);
                case WeenieType.Portal:
                    return new Portal(weenie, guid);
                case WeenieType.Book:
                    return new Book(weenie, guid);
                case WeenieType.PKModifier:
                    return new PKModifier(weenie, guid);
                case WeenieType.Cow:
                    return new Cow(weenie, guid);
                case WeenieType.Creature:
                    return new Creature(weenie, guid);
                case WeenieType.Container:
                    return new Container(weenie, guid);
                case WeenieType.Scroll:
                    return new Scroll(weenie, guid);
                case WeenieType.Vendor:
                    return new Vendor(weenie, guid);
                case WeenieType.Coin:
                    return new Coin(weenie, guid);
                case WeenieType.Key:
                    return new Key(weenie, guid);
                case WeenieType.Food:
                    return new Food(weenie, guid);
                case WeenieType.Gem:
                    if (weenie.WeenieClassId == SlayerGem.DormantWeenieClassId || weenie.WeenieClassId == SlayerGem.ChargedWeenieClassId)
                        return new SlayerGem(weenie, guid);
                    if (weenie.WeenieClassId == NomadRitualRune.NomadRitualRuneWeenieClassId)
                        return new NomadRitualRune(weenie, guid);
                    if (weenie.WeenieClassId == FlutterStone.FlutterStoneWeenieClassId)
                        return new FlutterStone(weenie, guid);
                    return new Gem(weenie, guid);
                case WeenieType.Game:
                    return new Game(weenie, guid);
                case WeenieType.GamePiece:
                    return new GamePiece(weenie, guid);
                case WeenieType.AllegianceBindstone:
                    return new Bindstone(weenie, guid);
                case WeenieType.Clothing:
                    return new Clothing(weenie, guid);
                case WeenieType.MeleeWeapon:
                    return new MeleeWeapon(weenie, guid);
                case WeenieType.MissileLauncher:
                    return new MissileLauncher(weenie, guid);
                case WeenieType.Ammunition:
                    if (weenie.WeenieClassId == UniversalAmmunition.UniversalWeenieClassId)
                        return new UniversalAmmunition(weenie, guid);
                    return new Ammunition(weenie, guid);
                case WeenieType.Missile:
                    return new Missile(weenie, guid);
                case WeenieType.Corpse:
                    return new Corpse(weenie, guid);
                case WeenieType.Chest:
                    return new Chest(weenie, guid);
                case WeenieType.Stackable:
                    return new Stackable(weenie, guid);
                case WeenieType.SpellComponent:
                    return new SpellComponent(weenie, guid);
                case WeenieType.Switch:
                    return new Switch(weenie, guid);
                case WeenieType.AdvocateFane:
                    return new AdvocateFane(weenie, guid);
                case WeenieType.AdvocateItem:
                    return new AdvocateItem(weenie, guid);
                case WeenieType.Healer:
                    return new Healer(weenie, guid);
                case WeenieType.Lockpick:
                    return new Lockpick(weenie, guid);
                case WeenieType.Caster:
                    return new Caster(weenie, guid);
                case WeenieType.ProjectileSpell:
                    return new SpellProjectile(weenie, guid);
                case WeenieType.HotSpot:
                    return new Hotspot(weenie, guid);
                case WeenieType.ManaStone:
                    return new ManaStone(weenie, guid);
                case WeenieType.House:
                    return new House(weenie, guid);
                case WeenieType.SlumLord:
                    return new SlumLord(weenie, guid);
                case WeenieType.Storage:
                    return new Storage(weenie, guid);
                case WeenieType.Hook:
                    return new Hook(weenie, guid);
                case WeenieType.Hooker:
                    return new Hooker(weenie, guid);
                case WeenieType.HousePortal:
                    return new HousePortal(weenie, guid);
                case WeenieType.SkillAlterationDevice:
                    return new SkillAlterationDevice(weenie, guid);
                case WeenieType.PressurePlate:
                    return new PressurePlate(weenie, guid);
                case WeenieType.PetDevice:
                    return new PetDevice(weenie, guid);
                case WeenieType.Pet:
                    return new Pet(weenie, guid);
                case WeenieType.CombatPet:
                    return new CombatPet(weenie, guid);
                case WeenieType.Allegiance:
                    return new Allegiance(weenie, guid);
                case WeenieType.AugmentationDevice:
                    return new AugmentationDevice(weenie, guid);
                case WeenieType.AttributeTransferDevice:
                    return new AttributeTransferDevice(weenie, guid);
                case WeenieType.CraftTool:
                    if (weenie.WeenieClassId == 420420420)
                        return new RandomDye(weenie, guid);
                    return new CraftTool(weenie, guid);
                case WeenieType.LightSource:
                    return new LightSource(weenie, guid);
                default:
                    return new GenericObject(weenie, guid);
            }
        }

        /// <summary>
        /// Restore a WorldObject from the database.
        /// Any properties tagged as Ephemeral will be removed from the biota.
        /// </summary>
        public static WorldObject CreateWorldObject(ACE.Entity.Models.Biota biota)
        {
            // Foci must be real Container instances for pack slots + put-in-container actions.
            if (biota.WeenieClassId == 15268 || biota.WeenieClassId == 15269 || biota.WeenieClassId == 15270 || biota.WeenieClassId == 15271 || biota.WeenieClassId == 43173)
                return new Container(biota);

            if (biota.WeenieClassId == RallyBannerItem.DefaultWeenieClassId || biota.WeenieClassId == DerpACEConfig.RallyBannerItemWcid)
                return new RallyBannerItem(biota);

            if (biota.WeenieClassId == RallyBannerDeployed.DefaultWeenieClassId || biota.WeenieClassId == DerpACEConfig.RallyBannerVisualWcid)
                return new RallyBannerDeployed(biota);

            if (biota.WeenieClassId == NomadRunePouch.NomadRunePouchWeenieClassId)
                return new NomadRunePouch(biota);
            if (PathwardenRobeWcids.Contains(biota.WeenieClassId))
            {
                var robe = new Clothing(biota);
                TryOpenPathwardenRobeFeet(robe);
                return robe;
            }

            if (biota.WeenieType == WeenieType.Generic && MountManager.TryGetDevice(biota.WeenieClassId, out _))
                return new MountDevice(biota);

            switch (biota.WeenieType)
            {
                case WeenieType.Undef:
                    return null;
                case WeenieType.LifeStone:
                    return new Lifestone(biota);
                case WeenieType.Door:
                    return new Door(biota);
                case WeenieType.Portal:
                    return new Portal(biota);
                case WeenieType.Book:
                    return new Book(biota);
                case WeenieType.PKModifier:
                    return new PKModifier(biota);
                case WeenieType.Cow:
                    return new Cow(biota);
                case WeenieType.Creature:
                    return new Creature(biota);
                case WeenieType.Container:
                    return new Container(biota);
                case WeenieType.Scroll:
                    return new Scroll(biota);
                case WeenieType.Vendor:
                    return new Vendor(biota);
                case WeenieType.Coin:
                    return new Coin(biota);
                case WeenieType.Key:
                    return new Key(biota);
                case WeenieType.Food:
                    return new Food(biota);
                case WeenieType.Gem:
                    if (biota.WeenieClassId == SlayerGem.DormantWeenieClassId || biota.WeenieClassId == SlayerGem.ChargedWeenieClassId)
                        return new SlayerGem(biota);
                    if (biota.WeenieClassId == NomadRitualRune.NomadRitualRuneWeenieClassId)
                        return new NomadRitualRune(biota);
                    if (biota.WeenieClassId == FlutterStone.FlutterStoneWeenieClassId)
                        return new FlutterStone(biota);
                    return new Gem(biota);
                case WeenieType.Game:
                    return new Game(biota);
                case WeenieType.GamePiece:
                    return new GamePiece(biota);
                case WeenieType.AllegianceBindstone:
                    return new Bindstone(biota);
                case WeenieType.Clothing:
                    return new Clothing(biota);
                case WeenieType.MeleeWeapon:
                    return new MeleeWeapon(biota);
                case WeenieType.MissileLauncher:
                    return new MissileLauncher(biota);
                case WeenieType.Ammunition:
                    if (biota.WeenieClassId == UniversalAmmunition.UniversalWeenieClassId)
                        return new UniversalAmmunition(biota);
                    return new Ammunition(biota);
                case WeenieType.Missile:
                    return new Missile(biota);
                case WeenieType.Corpse:
                    return new Corpse(biota);
                case WeenieType.Chest:
                    return new Chest(biota);
                case WeenieType.Stackable:
                    return new Stackable(biota);
                case WeenieType.SpellComponent:
                    return new SpellComponent(biota);
                case WeenieType.Switch:
                    return new Switch(biota);
                case WeenieType.AdvocateFane:
                    return new AdvocateFane(biota);
                case WeenieType.AdvocateItem:
                    return new AdvocateItem(biota);
                case WeenieType.Healer:
                    return new Healer(biota);
                case WeenieType.Lockpick:
                    return new Lockpick(biota);
                case WeenieType.Caster:
                    return new Caster(biota);
                case WeenieType.HotSpot:
                    return new Hotspot(biota);
                case WeenieType.ManaStone:
                    return new ManaStone(biota);
                case WeenieType.House:
                    return new House(biota);
                case WeenieType.SlumLord:
                    return new SlumLord(biota);
                case WeenieType.Storage:
                    return new Storage(biota);
                case WeenieType.Hook:
                    return new Hook(biota);
                case WeenieType.Hooker:
                    return new Hooker(biota);
                case WeenieType.HousePortal:
                    return new HousePortal(biota);
                case WeenieType.SkillAlterationDevice:
                    return new SkillAlterationDevice(biota);
                case WeenieType.PressurePlate:
                    return new PressurePlate(biota);
                case WeenieType.PetDevice:
                    return new PetDevice(biota);
                case WeenieType.Pet:
                    return new Pet(biota);
                case WeenieType.CombatPet:
                    return new CombatPet(biota);
                case WeenieType.Allegiance:
                    return new Allegiance(biota);
                case WeenieType.AugmentationDevice:
                    return new AugmentationDevice(biota);
                case WeenieType.AttributeTransferDevice:
                    return new AttributeTransferDevice(biota);
                case WeenieType.CraftTool:
                    if (biota.WeenieClassId == 420420420)
                        return new RandomDye(biota);
                    return new CraftTool(biota);
                case WeenieType.LightSource:
                    return new LightSource(biota);
                default:
                    return new GenericObject(biota);
            }
        }

        /// <summary>
        /// Restore a WorldObject from the database.
        /// Any properties tagged as Ephemeral will be removed from the biota.
        /// </summary>
        public static WorldObject CreateWorldObject(Biota databaseBiota)
        {
            var biota = ACE.Database.Adapter.BiotaConverter.ConvertToEntityBiota(databaseBiota);

            return CreateWorldObject(biota);
        }

        /// <summary>
        /// This will create a list of WorldObjects, all with new GUIDs and for every position provided.
        /// </summary>
        public static List<WorldObject> CreateNewWorldObjects(List<LandblockInstance> sourceObjects, List<Biota> biotas, uint? restrict_wcid = null)
        {
            var results = new List<WorldObject>();

            // spawn direct landblock objects
            foreach (var instance in sourceObjects.Where(x => x.IsLinkChild == false))
            {
                var weenie = DatabaseManager.World.GetCachedWeenie(instance.WeenieClassId);

                if (weenie == null)
                {
                    log.Warn($"CreateNewWorldObjects: Database does not contain weenie {instance.WeenieClassId} for instance 0x{instance.Guid:X8} at {new Position(instance.ObjCellId, instance.OriginX, instance.OriginY, instance.OriginZ, instance.AnglesX, instance.AnglesY, instance.AnglesZ, instance.AnglesW).ToLOCString()}");
                    continue;
                }

                if (restrict_wcid != null && restrict_wcid.Value != instance.WeenieClassId)
                    continue;

                var guid = new ObjectGuid(instance.Guid);

                WorldObject worldObject;

                var biota = biotas.FirstOrDefault(b => b.Id == instance.Guid);
                if (biota == null)
                {
                    worldObject = CreateWorldObject(weenie, guid);

                    worldObject.Location = new Position(instance.ObjCellId, instance.OriginX, instance.OriginY, instance.OriginZ, instance.AnglesX, instance.AnglesY, instance.AnglesZ, instance.AnglesW);
                }
                else
                {
                    worldObject = CreateWorldObject(biota);

                    var useAuthoritativeWorldPlacement = worldObject is Game game && game.IsAyanUlgrimChessboard;
                    if (useAuthoritativeWorldPlacement || worldObject.Location == null)
                    {
                        if (worldObject.Location == null)
                            log.Warn($"CreateNewWorldObjects: {worldObject.Name} (0x{worldObject.Guid}) Location was null. CreationTimestamp = {worldObject.CreationTimestamp} ({Common.Time.GetDateTimeFromTimestamp(worldObject.CreationTimestamp ?? 0).ToLocalTime().ToCommonString()}) | Location restored from world db instance.");

                        worldObject.Location = new Position(instance.ObjCellId, instance.OriginX, instance.OriginY, instance.OriginZ, instance.AnglesX, instance.AnglesY, instance.AnglesZ, instance.AnglesW);
                    }
                }

                if (worldObject != null)
                {
                    // queue linked child objects
                    foreach (var link in instance.LandblockInstanceLink)
                    {
                        var linkInstance = sourceObjects.FirstOrDefault(x => x.Guid == link.ChildGuid);

                        if (linkInstance != null)
                            worldObject.LinkedInstances.Add(linkInstance);
                    }

                    results.Add(worldObject);
                }
            }
            return results;
        }

        /// <summary>
        /// Creates a list of WorldObjects from a list of Biotas
        /// </summary>
        public static List<WorldObject> CreateWorldObjects(List<ACE.Database.Models.Shard.Biota> biotas)
        {
            var results = new List<WorldObject>();

            foreach (var biota in biotas)
            {
                var worldObject = CreateWorldObject(biota);
                //worldObject.CalculateObjDesc();

                if (worldObject != null)
                    results.Add(worldObject);
            }
            return results;
        }

        /// <summary>
        /// This will create a new WorldObject with a new GUID.
        /// </summary>
        public static WorldObject CreateNewWorldObject(Weenie weenie)
        {
            var guid = GuidManager.NewDynamicGuid();

            var worldObject = CreateWorldObject(weenie, guid);

            if (worldObject == null)
                GuidManager.RecycleDynamicGuid(guid);
            else
                TryApplyDerpObjectFixups(worldObject);

            return worldObject;
        }

        private static readonly HashSet<uint> PathwardenRobeWcids = new HashSet<uint>
        {
            40439,
            40454,
            40455,
            40456,
            ACE.Server.DerpAce.HardcodedWeenies.NomadPathwardenRobeWeenieClassId,
        };

        private static void TryApplyDerpObjectFixups(WorldObject wo)
        {
            TryApplyPrePatchVariant(wo);
            TryOpenPathwardenRobeFeet(wo);
        }

        private static void TryOpenPathwardenRobeFeet(WorldObject wo)
        {
            if (wo == null || !PathwardenRobeWcids.Contains(wo.WeenieClassId))
                return;

            if (wo.ValidLocations.HasValue)
                wo.ValidLocations = wo.ValidLocations.Value & ~EquipMask.FootWear;

            if (wo.ClothingPriority.HasValue)
                wo.ClothingPriority = wo.ClothingPriority.Value & ~CoverageMask.Feet;

            if (wo.VisualClothingPriority.HasValue)
                wo.VisualClothingPriority = wo.VisualClothingPriority.Value & ~CoverageMask.Feet;
        }

        /// <summary>
        /// DerpACE: Certain WCIDs (currently 8489) have a small chance to roll as a "pre-patch" visual
        /// variant on creation. When selected, the world object is retagged with a [PP] suffix in its
        /// Name and re-skinned with the legacy Setup/ClothingBase/PaletteBase from <see cref="DerpACEConfig"/>,
        /// then assigned a random valid PaletteTemplate from the dat clothing table.
        /// </summary>
        private static void TryApplyPrePatchVariant(WorldObject wo)
        {
            if (wo == null) return;
            if (wo.WeenieClassId != 8489) return;
            if (!ACE.Server.Managers.DerpACEConfig.EnablePrePatchVariants) return;

            var chance = ACE.Server.Managers.DerpACEConfig.PrePatch8489Chance;
            if (chance <= 0f) return;

            if (ACE.Common.ThreadSafeRandom.Next(0.0f, 1.0f) >= chance) return;

            var setupId       = ACE.Server.Managers.DerpACEConfig.PrePatch8489SetupId;
            var clothingBase  = ACE.Server.Managers.DerpACEConfig.PrePatch8489ClothingBase;
            var paletteBase   = ACE.Server.Managers.DerpACEConfig.PrePatch8489PaletteBase;

            try
            {
                wo.SetupTableId = setupId;
                wo.ClothingBase = clothingBase;
                wo.PaletteBaseId = paletteBase;

                // Roll a random PaletteTemplate from the dat-assigned palettes on the legacy ClothingBase
                var clothingTable = DatLoader.DatManager.PortalDat.ReadFromDat<DatLoader.FileTypes.ClothingTable>(clothingBase);
                if (clothingTable != null && clothingTable.ClothingSubPalEffects != null && clothingTable.ClothingSubPalEffects.Count > 0)
                {
                    var paletteKeys = clothingTable.ClothingSubPalEffects.Keys.ToList();
                    var picked = paletteKeys[ACE.Common.ThreadSafeRandom.Next(0, paletteKeys.Count - 1)];
                    var sub = clothingTable.ClothingSubPalEffects[picked];

                    wo.PaletteTemplate = (int)picked;
                    if (sub != null && sub.Icon > 0)
                        wo.IconId = sub.Icon;

                    wo.Shade = ACE.Common.ThreadSafeRandom.Next(0.0f, 1.0f);
                }

                if (!string.IsNullOrEmpty(wo.Name) && !wo.Name.EndsWith("[PP]"))
                    wo.Name = wo.Name + " [PP]";
            }
            catch (System.Exception ex)
            {
                log.Warn($"TryApplyPrePatchVariant: failed to apply PP variant to {wo.Name} (0x{wo.Guid}:{wo.WeenieClassId}) - {ex.Message}");
            }
        }

        /// <summary>
        /// This will create a new WorldObject with a new GUID.
        /// It will return null if weenieClassId was not found.
        /// </summary>
        public static WorldObject CreateNewWorldObject(uint weenieClassId)
        {
            var weenie = DatabaseManager.World.GetCachedWeenie(weenieClassId);

            if (weenie == null)
                return null;

            return CreateNewWorldObject(weenie);
        }

        /// <summary>
        /// This will create a new WorldObject with a new GUID.
        /// It will return null if weenieClassName was not found.
        /// </summary>
        public static WorldObject CreateNewWorldObject(string weenieClassName)
        {
            var weenie = DatabaseManager.World.GetCachedWeenie(weenieClassName);

            if (weenie == null)
                return null;

            return CreateNewWorldObject(weenie.WeenieClassId);
        }

        /// <summary>
        /// Creates a new WorldObject from a CreateList item
        /// </summary>
        public static WorldObject CreateNewWorldObject(PropertiesCreateList item)
        {
            var isTreasure = (item.DestinationType & DestinationType.Treasure) != 0;

            var wo = CreateNewWorldObject(item.WeenieClassId);

            if (wo == null) return null;

            wo.DestinationType = (DestinationType)item.DestinationType;

            if (item.StackSize > 1)
                wo.SetStackSize(item.StackSize);

            if (item.Palette > 0)
                wo.PaletteTemplate = item.Palette;

            // if treasure, this is probability instead of shade
            if (!isTreasure)
                wo.Shade = item.Shade;

            return wo;
        }
    }
}
