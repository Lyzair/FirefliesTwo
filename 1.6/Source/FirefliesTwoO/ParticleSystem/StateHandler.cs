using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace FirefliesTwoO
{
    public static class StateHandler
    {
        /// <summary>
        /// Whether this client should draw the particles now: the map is on screen (not the world view) and
        /// no gravship cutscene runs. Local view state - only ever used for rendering.
        /// </summary>
        public static bool IsVisible(Map map)
        {
            return map != null && map == Find.CurrentMap
                && WorldRendererUtility.DrawingMap
                && !WorldComponent_GravshipController.CutsceneInProgress;
        }

        /// <summary>
        /// Determines if the system is currently active for a given <see cref="Map"/> based on weather, temperature, season, and sunlight conditions.
        /// </summary>
        /// <param name="map">
        /// The <see cref="Map"/> for which the active state is to be determined. If null, the method returns false.
        /// </param>
        /// <returns>
        /// A boolean indicating whether the system is active for the provided map.
        /// </returns>
        /// <remarks>
        /// The result is simulation state: it decides
        /// <see cref="MapComponent_NightlySpawning.ParticlesSpawned"/>, which gates the FF_SawFireflies memory
        /// and the chase-fireflies joy job. It must therefore depend on the map alone, never on what this
        /// client happens to be looking at - the camera (world view), <c>Find.CurrentMap</c> at first use, or
        /// a cutscene. Whether the particles are drawn is decided separately, per frame, by the map component.
        /// </remarks>
        public static bool IsActive(Map map, float currentSunGlow)
        {
            NightlySpawningExtension ext = map?.Biome?.GetModExtension<NightlySpawningExtension>();
            if (map == null || ext == null) return false;
            
            if (map.Biome.workerClass == typeof(BiomeWorker_Space)
                || map.Biome == BiomeDefOf.Space) return false;
            if (map.TileInfo.WaterCovered) return false;
            if (map.Biome.inVacuum) return false;
            if (map.IsPocketMap && !map.pocketTileInfo.OnSurface) return false;
            
            Season curSeason = GenLocalDate.Season(map);
            if (!ext.biomeAllowInWinter 
                && (curSeason is Season.Winter or Season.PermanentWinter)) 
                return false;
            
            if (map.mapTemperature?.OutdoorTemp > ext.biomeAllowedTempRange.max 
                || map.mapTemperature?.OutdoorTemp < ext.biomeAllowedTempRange.min) 
                return false;
            
            if (currentSunGlow > FFDefOf.FF_Config.sunGlowThreshold)
            {
                if (ModLister.OdysseyInstalled && map.Biome == BiomeDefOf.Glowforest)
                {
                    return true;
                }
                return false;
            }
            
            return map.weatherManager?.curWeather == WeatherDefOf.Clear;
        }

        /// <summary>
        /// Destroys a given particle system by removing its associated GameObject from the scene.
        /// </summary>
        /// <param name="particleSystem">
        /// The <see cref="ParticleSystem"/> to be destroyed. If null, the method performs no actions.
        /// </param>
        public static void DestroyParticleSystem(ParticleSystem particleSystem)
        {
            if (particleSystem is null) return;
            Object.Destroy(particleSystem.gameObject);
        }

        /// <summary>
        /// Restores the state of a given particle system, including its active status and simulation speed.
        /// </summary>
        /// <param name="particleSystem">
        /// The <see cref="ParticleSystem"/> to modify. If null, the method performs no actions.
        /// </param>
        /// <param name="isSystemActive">
        /// A boolean value indicating whether the particle system should be active or inactive.
        /// If true, the particle system is activated and starts playing. If false, it is deactivated and stopped.
        /// </param>
        /// <param name="simulationSpeed">
        /// The speed at which the particle system simulates, controlling the speed of particle emission and movement.
        /// </param>
        public static void RestoreParticleSystemState(
            ParticleSystem particleSystem, bool isSystemActive, float simulationSpeed)
        {
            if (particleSystem is null) return;
            particleSystem.gameObject.SetActive(isSystemActive);

            if (isSystemActive)
            {
                particleSystem.Play();
            }
            else
            {
                particleSystem.Stop();
            }
            ParticleSystem.MainModule mainModule = particleSystem.main;
            mainModule.simulationSpeed = simulationSpeed;
        }
        
        /// <summary>
        /// Sets the activation state of the specified particle system.
        /// </summary>
        /// <param name="particleSystem">
        /// The <see cref="ParticleSystem"/> to modify. If null, the method performs no actions.
        /// </param>
        /// <param name="isActive">
        /// A boolean value indicating whether the particle system should be active or inactive.
        /// If true, the particle system is activated and starts playing. If false, it is deactivated and stopped.
        /// </param>
        public static void SetParticleSystemState(ParticleSystem particleSystem, bool isActive)
        {
            if (particleSystem is null) return;
            if (isActive)
            {
                particleSystem.gameObject.SetActive(true);
                particleSystem.Play();
            }
            else
            {
                particleSystem.gameObject.SetActive(false);
                particleSystem.Stop();
            }
        }
    }
}