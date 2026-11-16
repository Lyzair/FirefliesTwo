using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace FirefliesTwoO
{
    public class MapComponent_NightlySpawning : MapComponent
    {
        public bool ParticlesSpawned;
        
        private const float MaxParticlesMultiplier = 0.5f;
        private const float EmissionRateBase = 0.25f;
        private const float EmissionRatePower = 2.7f;
        private const float ParticleAlpha = 2.5f;
        
        private NightlySpawningExtension _ext;
        private ParticleSystem _particleSystem;
        private MeshManager _meshManager;
        private MapCellValidator _cellValidator;
        private List<IntVec3> _validEmissionCells;
        private Mesh _spawnAreaMesh;
        private bool _isSystemActive;
        private float _simulationSpeed;
        private int _mapID;
        private bool _allColumnsValidated;
        private bool _visible;
        private int _loadedColumn;
        private List<IntVec3> _loadedCells;
        
        public List<IntVec3> ValidEmissionCells => _validEmissionCells;
        public List<IntVec3> ValidChaseCells { get; set; }
        private static bool DrawMeshNow => MeshOverlayDrawer.DrawFireflySpawnMesh;
        private static bool DrawChaseCellsNow => MeshOverlayDrawer.DrawValidChaseCells;
        
        public MapComponent_NightlySpawning(Map map) : base(map) { }
        
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (!TryInitBiomeExtension()) return;

            LongEventHandler.ExecuteWhenFinished(InitializeMapSystems);
        }
        
        public override void MapRemoved()
        {
            base.MapRemoved();
            StateHandler.DestroyParticleSystem(_particleSystem);
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            
            // Simulation: depends on the map only (see StateHandler.IsActive), never on whether this
            // client managed to build a particle system or is looking at the map.
            if (_meshManager is null) return;
            
            float currentSunGlow = GenCelestial.CurCelestialSunGlow(map);
            bool isActive = StateHandler.IsActive(map, currentSunGlow);
            switch (isActive)
            {
                case true when !ParticlesSpawned:
                    ActivateParticleSystem();
                    break;
                case false when ParticlesSpawned:
                    DeactivateParticleSystem();
                    break;
            }
            
            if (!isActive) return;
            if (_allColumnsValidated) return;
            _allColumnsValidated = _meshManager.ValidateCells();
            
            if (!_allColumnsValidated) return;
            OnValidationComplete();
        }

        private void OnValidationComplete()
        {
            _validEmissionCells = _meshManager.FinalValidCells;
            if (_particleSystem is null) return;
            
            _meshManager.ConstructMesh(_spawnAreaMesh);
            ParticleSystem.ShapeModule shapeModule = _particleSystem.shape;
            shapeModule.mesh = _spawnAreaMesh;
            UpdateParticleSystemParameters();
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            if (_particleSystem is null) return;
            
            // Rendering only: show the particles while the fireflies are out AND this client looks at the map
            bool visible = _isSystemActive && StateHandler.IsVisible(map);
            if (visible == _visible) return;
            _visible = visible;
            StateHandler.SetParticleSystemState(_particleSystem, visible);
        }
        
        public override void MapComponentDraw()
        {
            if (WorldComponent_GravshipController.CutsceneInProgress) return;
            if (_particleSystem is null) return;
            UpdateSimulationSpeed();

            if (DrawMeshNow)
            {
                if (ValidEmissionCells is { Count: > 0 })
                {
                    MeshOverlayDrawer.DrawMeshArea(ValidEmissionCells, ColorManager.BlueEmission);
                }
            }
            
            if (DrawChaseCellsNow)
            {
                if (ValidChaseCells is { Count: > 0 })
                {
                    MeshOverlayDrawer.DrawMeshArea(ValidChaseCells, ColorManager.RedEmission);
                }
            }
        }
        
        private void InitializeMapSystems()
        {
            if (_particleSystem is not null) return;
            
            if (_ext == null && !TryInitBiomeExtension())
                return;
            
            _mapID = map.GetHashCode();
            _spawnAreaMesh = new Mesh();
            _cellValidator = new MapCellValidator(map);
            _meshManager = new MeshManager(map, _cellValidator.IsCellValidForParticleEmissionMesh);
            _particleSystem = Builder.CreateFireflyParticleSystem(_mapID);
            _particleSystem.transform.position = Vector3.zero;
            
            ColorManager.GetBaseColorGradient(_particleSystem);
            ColorManager.SetParticleAlpha(_particleSystem, ParticleAlpha);
            // Hidden until MapComponentUpdate finds the map on screen
            StateHandler.RestoreParticleSystemState(_particleSystem, false, _simulationSpeed);
            _visible = false;
            
            // Carry on with the saved validation pass instead of starting over (Multiplayer join/resync)
            if (_loadedCells != null && ParticlesSpawned)
            {
                _meshManager.Restore(_loadedColumn, _loadedCells);
                if (_meshManager.Complete)
                {
                    _allColumnsValidated = true;
                    OnValidationComplete();
                }
            }
            _loadedCells = null;
        }
        
        private bool CanAccessBiome()
        {
            if (map == null) return false;
            if (Find.World == null) return false;

            int tile = map.Tile;
            if (tile < 0) return false;

            int tilesCount = Find.WorldGrid?.TilesCount ?? 0;
            return tile < tilesCount;
        }
        
        private bool TryInitBiomeExtension()
        {
            if (!CanAccessBiome())
                return false;

            var biome = map.Biome;
            if (biome == null) return false;

            if (!biome.HasModExtension<NightlySpawningExtension>())
                return false;

            _ext = biome.GetModExtension<NightlySpawningExtension>();
            return _ext != null;
        }
        
        private void ActivateParticleSystem()
        {
            ParticlesSpawned = true;
            _isSystemActive = true;
        }

        private void DeactivateParticleSystem()
        {
            ParticlesSpawned = false;
            _isSystemActive = false;
            _allColumnsValidated = false;
            _validEmissionCells?.Clear();
            _meshManager?.Reset();
            _spawnAreaMesh?.Clear();
        }
        
        private void UpdateParticleSystemParameters()
        {
            ParticleSystem.MainModule main = _particleSystem.main;
            ParticleSystem.EmissionModule emission = _particleSystem.emission;

            main.maxParticles = Mathf.FloorToInt(_validEmissionCells.Count * MaxParticlesMultiplier);
            
            int validCellsCount = _validEmissionCells.Count;
            float rawEmissionRate = validCellsCount * Mathf.Pow(EmissionRateBase, EmissionRatePower);
            float biomeAdjustedEmissionRate = rawEmissionRate * BaseEmissionRateFactor();
            float finalEmissionRate = Mathf.Max(4, Mathf.FloorToInt(biomeAdjustedEmissionRate));
            
            emission.rateOverTime = finalEmissionRate;
        }
        
        private void UpdateSimulationSpeed()
        {
            ParticleSystem.MainModule main = _particleSystem.main;
            main.simulationSpeed = (float)Find.TickManager.CurTimeSpeed * 1f;
        }
        
        private float BaseEmissionRateFactor()
        {
            if (FFMod.mod.settings.biomeSpawnRates
                .TryGetValue(map.Biome.defName, out float customBiomeEmissionRate))
            {
                return customBiomeEmissionRate > 0f ? customBiomeEmissionRate : 1f;
            }
            return _ext.biomeEmissionRate > 0f ? _ext.biomeEmissionRate : 1f;
        }
        
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ParticlesSpawned, "particlesSpawned", defaultValue: false);
            Scribe_Values.Look(ref _isSystemActive, "isSystemActive", defaultValue: false);
            Scribe_Values.Look(ref _simulationSpeed, "simulationSpeed", defaultValue: 1f);
            
            // The emission-cell validation pass is simulation state (it feeds the chase job), so a loaded game
            // must resume it where the saver was, not restart it
            int column = 0;
            List<IntVec3> cells = null;
            if (Scribe.mode == LoadSaveMode.Saving && _meshManager != null && ParticlesSpawned)
            {
                column = _meshManager.CurrentColumn;
                cells = _meshManager.FinalValidCells;
            }
            Scribe_Values.Look(ref column, "validatedColumns", defaultValue: 0);
            Scribe_Collections.Look(ref cells, "validatedCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                _loadedColumn = column;
                _loadedCells = cells;
            }
        }
    }
}