using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

using Starlight.Expansion;
using Starlight.Storage;
using Starlight.Enums;

[assembly: MelonInfo(typeof(SlimeCorralSpawn.ModEntry), "Custom Ranch Builder", SlimeCorralSpawn.ModEntry.Version, "ALKA")]
[assembly: MelonGame("MonomiPark", "SlimeRancher2")]
[assembly: HarmonyDontPatchAll]
[assembly: System.Reflection.AssemblyVersion("2.4.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.4.0.0")]
[assembly: System.Reflection.AssemblyMetadata("minimum_sce", "5.0.0")]

namespace SlimeCorralSpawn
{
    public class ModEntry : MelonMod
    {
        public const string PackageId = "com.alka.customranchbuilder";
        public static ModEntry Instance { get; private set; }

        private static readonly HashSet<string> _loggedErrors = new HashSet<string>();

        private static Camera _mainCamera;
        internal static Camera GetMainCamera()
        {
            if (_mainCamera == null || !_mainCamera.enabled) _mainCamera = Camera.main;
            return _mainCamera;
        }

        // Transición pausa→no pausa: SÓLO el primer frame tras reanudar se salta COMPLETO
        // (OnUpdate + OnLateUpdate + OnGUI) para que el juego se estabilice sin interferencia del mod.
        private static bool _prevPaused;
        // Tras reanudar (despausar), saltamos VARIOS frames de trabajo del mod para que el juego termine su
        // propia reanudación sin interferencia (resume más fluido). Lo decrementa OnLateUpdate.
        private static int _resumeSkip;
        /// <summary>El mod liberó el cursor al pausar → hay que devolver la mira al reanudar.</summary>
        private static bool _restoreCursorOnResume;

        // Detección ROBUSTA de cambio de partida: el slot VIVO de la partida actual. Si cambia, wipear TODO el
        // estado del mod (independiente del timing de escenas, que no era confiable).
        private static string _activeSlot;
        private static float _nextSlotCheck;

        // Marca de build: si NO ves esta línea EXACTA en el log, estás corriendo un DLL VIEJO (el juego estaba
        // abierto al copiar). Cambia el texto cada build importante para poder confirmar cuál está cargado.
        /// <summary>La version, escrita UNA sola vez.</summary>
        /// <remarks>
        /// Starlight y el cartel de arranque salen de la misma constante Version.
        /// </remarks>
        public const string Version = "2.4.0";
        internal static bool Quitting { get; private set; }

        public const string BuildTag = "Custom Ranch Builder " + Version + " Experimental - Starlight / Prism";

        // Starlight 5 dispatches these three Prism phases only to expansion callbacks.
        // Keep our assembly a single MelonMod. This adapter is never registered as a package.
        private sealed class PrismCallbacks : StarlightExpansionV01
        {
            protected override StarlightPackageInfo info => new() { ID=PackageId, Name="Custom Ranch Builder",
                Author="ALKA",Version=ModEntry.Version,UsePrism=true };
            internal StarlightPackageInfo Package=>info;
            internal bool savesEnabled;
            public override Starlight.Saving.RootSave OnSaveCustomSaveData(SavingGameSessionData session){
                if(!savesEnabled)return null;
                try{return SaveData.ModDataManager.Checkpoint();}
                catch(Exception e){LogErrorOnce("Starlight.Save",e);return null;}
            }
            public override void OnEarlyCustomSaveDataReceived(Starlight.Saving.RootSave data,LoadingGameSessionData session){
                SaveData.ModDataManager.Recovery=data as SaveData.RanchCheckpoint;
            }
            public override void OnEarlyNoCustomSaveDataReceived(LoadingGameSessionData session){
                SaveData.ModDataManager.Recovery=null;
            }
            public override void OnPrismCreateAdditions() => CustomSlimes.SlimeLibrary.Register();
            public override void AfterPrismCreateAdditions() => Spawners.SpawnerCatalog.Reset();
            public override void AfterPrismLargosCreated()
            {
                try { CustomSlimes.SpeciesLargos.Ready(); }
                catch (Exception ex) { LogErrorOnce("Prism.Largos",ex); }
                Spawners.SpawnerCatalog.Reset();
                LogInfo("[Startup] Prism registration complete.");
            }
        }

        private static readonly PrismCallbacks callbacks=new();
        public override void OnEarlyInitializeMelon()
        {
            // MelonLoader's Pastel checks NO_COLOR once, even if inherited from a launcher.
            try { MelonLoader.Pastel.ConsoleExtensions.Enable(); } catch (Exception ex) { LoggerInstance.Warning(ex.Message); }
            // Request Prism before Starlight.OnInitializeMelon decides which modules to load.
            var flag=HarmonyLib.AccessTools.Field(typeof(Starlight.StarlightEntryPoint),"ShouldEnablePrism");
            if(flag?.FieldType==typeof(bool))flag.SetValue(null,true);
            else LoggerInstance.Error("Starlight 5 Prism flag not found");
        }

        public override void OnInitializeMelon()
        {
            Instance = this;
            // Unity raises this before scene destruction. Melon's callback can arrive later.
            try { Application.quitting += (Il2CppSystem.Action)(System.Action)BeginShutdown; }
            catch (Exception ex) { LogErrorOnce("Lifetime.QuitEvent", ex); }
            try{
                // Use the Prism callback list directly. No runtime detour of Starlight's managed dispatcher.
                var field=HarmonyLib.AccessTools.Field(typeof(Starlight.StarlightEntryPoint),"ExpansionV01S");
                if(field?.GetValue(null) is not List<StarlightExpansionV01> hooks)
                    throw new MissingFieldException("Starlight 5 Prism callbacks");
                if(!hooks.Contains(callbacks))hooks.Add(callbacks);
                // The save dispatcher resolves the expansion ID through the package table, separately from the Prism list.
                var registry=HarmonyLib.AccessTools.Field(typeof(Starlight.StarlightEntryPoint),"Expansions");
                if(registry?.GetValue(null) is Dictionary<System.Reflection.Assembly,(Dictionary<StarlightExpansionVXX,StarlightPackageInfo>,HarmonyLib.Harmony)> packages){
                    var assembly=typeof(ModEntry).Assembly;
                    if(!packages.TryGetValue(assembly,out var entry))
                        packages.Add(assembly,entry=(new(),HarmonyInstance));
                    entry.Item1[callbacks]=callbacks.Package;
                    callbacks.savesEnabled=true;
                }
            }catch(Exception ex){LogErrorOnce("Prism.Install",ex);}
            try { Starlight.Utils.LanguageEUtil.AddLanguages("KEYS,en,es\ncrb.menu.title,Custom Ranch Builder,Custom Ranch Builder"); }
            catch (Exception ex) { LogErrorOnce("NativeMenu.Language", ex); }
            try { SceneBuilder.NativeSceneLoader.Initialize(); }
            catch (Exception ex) { LogErrorOnce("NativeScenes.Initialize", ex); }
            try { LoggerInstance.Msg("======== [SCS] " + BuildTag + " ========"); } catch { }

            try { Themes.UITextures.Initialize(); }
            catch (Exception ex) { LogErrorOnce("UITextures.Initialize", ex); }

            try { SaveData.ModDataManager.Initialize(); }
            catch (Exception ex) { LogErrorOnce("ModDataManager.Initialize", ex); }

            try { SaveData.ModPackManager.MaybeBackupOnModUpdate(); }
            catch (Exception ex) { LogErrorOnce("ModPackManager.MaybeBackupOnModUpdate", ex); }

            LogInfo("[Inicio] CRB listo. Parches de juego pendientes.");
        }

        public override void OnLateInitializeMelon()
        {
            try { Patches.GamePatches.ApplyPatches(); }
            catch (Exception ex) { LogErrorOnce("GamePatches.ApplyPatches", ex); }
            LogInfo("[Inicio] Parches CRB inicializados.");
        }

        /// <summary>Deja el juego COMO SI EL MOD NO ESTUVIERA: cierra sus menús, devuelve los action maps y
        /// libera el cursor. Se llama al pausar y al salir al menú principal — los dos momentos en los que el
        /// mod dejaba al jugador sin poder hacer clic.</summary>
        internal static void ReleaseEverythingForPause()
        {
            if(PaintTool.Active)PaintTool.Stop();
            if(Placement.RemoveTool.Active)Placement.RemoveTool.Stop();
            try { UI.PlotsMenuUI.CloseMenu(); } catch { }
            try { Spawners.SpawnerMenuUI.Close(); } catch { }
            try { CustomSlimes.MissionStations.Reset();CustomSlimes.WorldEncounters.Reset(); } catch(Exception ex){LogErrorOnce("Pause.Markers",ex);}
            try { Spawners.SpawnerMarkerLayer.Reset(); } catch { }
            try { Spawners.SpawnerPlaceTool.Cancel(); } catch { }
            try { SceneBuilder.SceneBuilderTool.SuspendInput(); } catch { }
            try { if (SceneBuilder.SectionStampTool.Active) SceneBuilder.SectionStampTool.Cancel(); } catch { }
            try { UI.GameInputBlock.ReleaseAll(); } catch { }        // devuelve los action maps del juego
            try { UI.PlotsMenuUI.ForceRestoreGameInput(); } catch { }  // el freeze propio del menú F5
            try { UI.CursorGuard.Free(); } catch { }                 // que SIEMPRE se pueda clickear
        }

        public override void OnFixedUpdate()
        {
            if (Quitting || !_startedGameplay) return;
            SaveData.StartupTrace.Mark("clima en física");
            CustomSlimes.WorldWeather.FixedTick();
            SaveData.StartupTrace.Mark("física de Unity");
        }

        public override void OnUpdate()
        {
            if (Quitting || !HasStartedGameplay()) return;
            // ★ RED DE SEGURIDAD DEL CURSOR — LO PRIMERO DE TODO ★
            //
            // Bug reportado desde Steam Deck: "no me deja seleccionar nada en el menú principal". La causa
            // es que varias herramientas del mod bloquean el cursor al cerrarse para devolverle la mira al
            // jugador, y si eso ocurre justo al salir al menú, el menú queda con el cursor bloqueado. Sin
            // puntero no se puede clickear NADA, ni el botón de salir del juego: hay que matar el proceso.
            //
            // Va antes de cualquier early-return (pausa, partida no lista, frames saltados) a propósito.
            // Cualquier return que se meta entre medio reintroduciría ese callejón sin salida.
            try { SaveData.StartupTrace.Frame(); } catch(Exception ex) { LogErrorOnce("StartupTrace",ex); }
            SaveData.StartupTrace.Mark("cursor y red");
            UI.CursorGuard.Tick();
            try { SceneBuilder.ToneTextures.Tick(); }
            catch(Exception e){LogErrorOnce("Tone.Textures",e);}
            try { SaveData.RanchNetwork.Tick(); } catch(Exception e) { LogErrorOnce("Network.Tick",e); }
            try { CustomSlimes.ChartStartup.Tick(); }
            catch(Exception e){CustomSlimes.ChartStartup.Stop();LogErrorOnce("Chart.Startup",e);}
            // La activación pendiente debe avanzar incluso durante una pausa de Unity.
            SaveData.StartupTrace.Mark("escenas nativas");
            try { SceneBuilder.NativeSceneLoader.Tick(); }
            catch (Exception ex) { LogErrorOnce("NativeScenes.Tick", ex); }
            // Starlight owns pause and controller focus while its canvas is active.
            bool ranchMenu = false;
            SaveData.StartupTrace.Mark("especies y menú");
            CustomSlimes.SpeciesRuntime.Tick();
            try { ranchMenu = CustomSlimes.RanchNavigation.Tick(); }
            catch (Exception ex) { LogErrorOnce("RanchNavigation.Tick", ex); }
            try { if(CustomSlimes.GordoPreview.Tick(ranchMenu))return; }
            catch(Exception e){CustomSlimes.GordoPreview.Cancel();LogErrorOnce("Gordo.Preview",e);}
            SaveData.StartupTrace.Mark("mundos y portal");
            try { CustomSlimes.OceanWorlds.Tick(); }
            catch (Exception ex) { LogErrorOnce("OceanWorlds", ex); }
            SaveData.StartupTrace.Mark("misiones");
            try { CustomSlimes.MissionLog.Tick(); }
            catch (Exception ex) { LogErrorOnce("WorldMissions",ex); }
            SaveData.StartupTrace.Mark("clima");
            try { CustomSlimes.WorldWeather.Tick(); }
            catch(Exception ex){ LogErrorOnce("Clima",ex); }
            SaveData.StartupTrace.Mark("entrada y caché");
            if (ranchMenu)
            {
                if(CustomSlimes.RanchScreen.Browsing)
                {
                    try { SceneBuilder.VerifiedPrefabCache.Tick(); SceneBuilder.AddressablesSafe.Tick(); }
                    catch(Exception ex){ LogErrorOnce("Browser.Load",ex); }
                }
                return;
            }

            // Skip COMPLETO en el primer frame tras reanudar: el juego necesita estabilizarse
            // sin interferencia del mod (cursor, inputs, textures, drivers, GUI).
            try
            {
                bool paused = UnityEngine.Time.timeScale == 0f;

                // ★ EL CLICK DERECHO SOLO NOS INCUMBE SI EL MOD ESTÁ EN EL MEDIO ★
                // Bug reportado: este manejador era GLOBAL y corría en cualquier situación. Al hacer click
                // derecho dentro de CUALQUIER menú del juego (tienda del santuario, menú del dron cuántico…)
                // llamaba a TryClosePauseMenu, que va a apretar el botón de cerrar del menú de pausa. Eso rompía
                // el menú abierto y dejaba el Escape enganchado abriendo la pausa en vez de cerrar lo que había.
                // OJO: `timeScale == 0` NO significa "menú de pausa" — las tiendas del juego también pausan.
                // Por eso ahora solo actuamos si el free cam del MOD está activo, que es el único caso en el que
                // el jugador necesita que lo saquemos nosotros.
                // Click derecho: SOLO sale del free cam del mod. Nada más. Ya no se toca el menú del juego.
                if (!Gadgets.GadgetEditor.ExternalFreeCamOwned && Gadgets.GadgetEditor.IsFreeCamActive()
                    && (InputHelper.GetMouseButtonDown(1) || InputHelper.GetKeyDown(KeyCode.Escape)))
                    Gadgets.GadgetEditor.OnGamePaused();

                // Procesar escape de freecam ANTES de que el pause bloquee — así salimos de freecam
                // aunque el juego ya haya seteado timeScale = 0.
                if (paused) try { Gadgets.GadgetEditor.OnGamePaused(); } catch { }

                // ★ AL PAUSAR, EL MOD SUELTA TODO ★
                // El bug: con el menú F5 abierto el mod DESACTIVA los action maps del juego (para que no muevas la
                // cámara ni tires cosas). Si en ese momento apretabas Escape, esta misma función cortaba por
                // `paused` y ya nadie volvía a activarlos → el menú de pausa quedaba inutilizable y el cursor
                // trabado. Ahora, en cuanto el juego se pausa, se cierran los menús del mod, se devuelve el input
                // y se libera el cursor. Vale para F5, Scene Tool, spawners y cualquier combinación.
                if (!_prevPaused && paused)
                {
                    // Solo soltamos si el mod TENÍA algo tomado. Si el jugador abrió una tienda del juego (que
                    // también pausa) y nosotros no reteníamos nada, no hay que meter mano en su interfaz.
                    bool teniamosAlgo = false;
                    try
                    {
                        teniamosAlgo = PaintTool.Active || Placement.RemoveTool.Active || UI.PlotsMenuUI.IsVisible || Spawners.SpawnerMenuUI.IsOpen
                                       || Spawners.SpawnerPlaceTool.Active || SceneBuilder.SceneBuilderTool.IsActive
                                       || SceneBuilder.SectionStampTool.Active
                                       || Gadgets.GadgetEditor.IsEditing
                                       || UI.GameInputBlock.Blocked;
                    }
                    catch { }
                    if (teniamosAlgo) ReleaseEverythingForPause();
                    _restoreCursorOnResume = teniamosAlgo;
                }
                if (_prevPaused && !paused) _resumeSkip = 3;   // transición reanudar → saltar frames
                _prevPaused = paused;
                if (paused)
                {
                    try { CustomSlimes.ChartStartup.RestorePaused(); }
                    catch(Exception e){LogErrorOnce("Chart.Restore",e);}
                    // No alcanza con soltar en la TRANSICIÓN: si el juego se pausa por un camino que no vemos
                    // (cinemática, diálogo, pérdida de foco), hay que asegurarse cada frame de que el mod no
                    // esté reteniendo ni el input ni el cursor.
                    // Solo si el mod está reteniendo algo. Si la pausa es de una tienda del juego y nosotros no
                    // tenemos nada tomado, el cursor es asunto suyo: tocarlo rompía sus menús.
                    try { if (UI.GameInputBlock.Blocked) { UI.GameInputBlock.ReleaseAll(); UI.CursorGuard.Free(); } } catch { }
                    return;
                }
                if (_resumeSkip > 0) return;   // OnLateUpdate lo decrementa al final del frame
            }
            catch { }

            // CLAVE anti-lag: el trabajo pesado (texturas + escaneo de materiales del juego) SOLO corre
            // cuando ya estamos en el rancho. En el menú principal no tocamos nada => carga rápida.
            // Devolver la mira tras la pausa: solo si estamos jugando y ningún menú del mod la necesita libre.
            if (_restoreCursorOnResume)
            {
                _restoreCursorOnResume = false;
                bool menuAbierto = false;
                try
                {
                    menuAbierto = UI.PlotsMenuUI.IsVisible || Spawners.SpawnerMenuUI.IsOpen
                                  || Spawners.SpawnerPlaceTool.Active || SceneBuilder.SceneBuilderTool.IsActive
                                  || SceneBuilder.SectionStampTool.Active
                                  || Gadgets.GadgetEditor.IsEditing;
                }
                catch { }
                if (!menuAbierto) { try { UI.CursorGuard.Lock(); } catch { } }
            }

            // RECONCILIACIÓN: si no hay NINGÚN menú del mod abierto, el mod no puede estar reteniendo el input
            // del juego. Cubre cualquier camino en el que un menú se cierre sin soltar lo que había pedido.
            try
            {
                if (UI.GameInputBlock.Blocked
                    && !UI.PlotsMenuUI.IsVisible && !Spawners.SpawnerMenuUI.IsOpen
                    && !Spawners.SpawnerPlaceTool.Active && !SceneBuilder.SceneBuilderTool.IsActive
                    && !SceneBuilder.SectionStampTool.Active
                    && !Gadgets.GadgetEditor.IsEditing && !PaintTool.PointerFree)
                    UI.GameInputBlock.ReleaseAll();
            }
            catch { }

            bool ranchReady = false;
            try { ranchReady = Placement.RealPlotFactory.ContextReady(); } catch { }

            // Fuera de la partida el mod no debe retener NADA. Cubre el caso reportado (cursor trabado en el
            // menú principal) venga de donde venga, incluso de una ruta que no hayamos previsto.
            if (!ranchReady)
            {
                try { if (UI.GameInputBlock.Blocked) UI.GameInputBlock.ReleaseAll(); } catch { }
                try { if (Cursor.lockState == CursorLockMode.Locked) UI.CursorGuard.Free(); } catch { }
            }

            try { SceneBuilder.VerifiedPrefabCache.Tick(); }
            catch (Exception ex) { LogErrorOnce("VerifiedPrefabCache.Tick", ex); }
            try { SceneBuilder.AddressablesSafe.Tick(); }
            catch (Exception ex) { LogErrorOnce("AddressablesSafe.Tick", ex); }

            if (ranchReady)
            {
                // DETECCIÓN DE CAMBIO DE PARTIDA (robusta, no depende del timing de escenas): si el slot VIVO
                // difiere del que tenemos cargado → wipear TODO el estado del mod antes de que se cargue/guarde
                // nada de la partida nueva. Esto es lo que impedía que las partidas nuevas arrancaran vacías.
                try
                {
                    if (Time.realtimeSinceStartup >= _nextSlotCheck)
                    {
                        _nextSlotCheck = Time.realtimeSinceStartup + 0.5f;
                        string live = SaveData.ModDataManager.PeekCurrentSlot();
                        if (!string.IsNullOrEmpty(live) && live != _activeSlot)
                        {
                            if (!string.IsNullOrEmpty(_activeSlot)) WipeAllModState();  // cambió de partida → limpiar
                            _activeSlot = live;
                        }
                    }
                }
                catch (Exception ex) { LogErrorOnce("SlotChangeCheck", ex); }

                // Prioridad 1: buscar material Lit del juego (presupuesto por frame, no escaneo de 2s).
                try { if (!Placement.PlacementManager.LitTemplateReady) Placement.PlacementManager.WarmLitTemplate(); }
                catch (Exception ex) { LogErrorOnce("WarmLitTemplate", ex); }

                // Texturas de esquina de la GUI: se construían la primera vez que abrías el F5 (8 texturas con
                // bucle por píxel en un solo frame = el tirón al abrir el menú). Se hacen acá, antes.
                try { Themes.UICards.Prewarm(); }
                catch (Exception ex) { LogErrorOnce("UICards.Prewarm", ex); }

                // Prioridad 2: pre-cargar albedo de disco SOLO cuando ya no hay plots/estructuras pendientes.
                try { Themes.TextureFactory.WarmStep(); }
                catch (Exception ex) { LogErrorOnce("TextureFactory.WarmStep", ex); }

                // Culling de luces: solo deja encendidas las más cercanas (HDRP cobra caro por luz).
                try { Placement.StructureLightHelper.Update(); }
                catch (Exception ex) { LogErrorOnce("StructureLightHelper.Update", ex); }

                try { Gadgets.GadgetPlacementHelper.Tick(); }
                catch (Exception ex) { LogErrorOnce("GadgetPlacementHelper.Tick", ex); }

                try { Gadgets.GadgetEditor.Update(); }
                catch (Exception ex) { LogErrorOnce("GadgetEditor.Update", ex); }

                // SceneBuilder: descubrimiento del catálogo de modelos, presupuestado (solo en el rancho).
                SaveData.StartupTrace.Mark("catálogo y celdas");
                try { long __t = System.Diagnostics.Stopwatch.GetTimestamp(); SceneBuilder.SceneModelLibrary.Tick(); ReportPerf("SceneScan/Store", __t); }
                catch (Exception ex) { LogErrorOnce("SceneModelLibrary.Tick", ex); }

                try { SceneBuilder.PlacedCellStreamer.Tick(); }
                catch (Exception ex) { LogErrorOnce("PlacedCellStreamer.Tick", ex); }

                try { SceneBuilder.SectionStampTool.Update(); }
                catch (Exception ex) { LogErrorOnce("SectionStampTool.Update", ex); }

                // Miniaturas: 1 render por frame, solo cuando el menú está abierto (lo pide DrawSceneBuilderTab).
                try { if (UI.PlotsMenuUI.IsVisible || SceneBuilder.SceneBuilderTool.ToolOpen) SceneBuilder.SceneThumbnailRenderer.Tick(); }
                catch (Exception ex) { LogErrorOnce("SceneThumbnailRenderer.Tick", ex); }
            }

            // Mando: el cursor virtual solo toma el puntero si hay un menu del mod abierto. Si lo tomara
            // durante el juego normal le estaria robando el control de la camara al jugador.
            try
            {
                bool menuAbierto = UI.PlotsMenuUI.IsVisible
                                   || Spawners.SpawnerMenuUI.IsOpen
                                   || PaintTool.PointerFree || Spawners.SpawnerPlaceTool.PointerFree
                                   || (!Spawners.SpawnerPlaceTool.Active &&
                                       ((SceneBuilder.SceneBuilderTool.ToolOpen && SceneBuilder.SceneBuilderTool.CursorUnlocked) ||
                                        Gadgets.GadgetEditor.CursorUnlocked));
                UI.VirtualCursor.Tick(menuAbierto);

                // Start belongs to the game's pause menu. View belongs to RT chat.
                if (Application.isFocused && !CustomSlimes.RanchNavigation.Active &&
                    (!menuAbierto || UI.PlotsMenuUI.IsVisible) &&
                    GamepadHelper.MenuHold &&
                    !ModKeybinds.IsDown(ModAction.OpenMenu) &&
                    !Starlight.Utils.MenuEUtil.isAnyPopUpOpen) UI.PlotsMenuUI.ToggleMenu();
            }
            catch (Exception ex) { LogErrorOnce("Gamepad.Tick", ex); }

            // Pasto bajo las parcelas: la cola de reintentos, porque al crearse todavia no tienen mallas.

            SaveData.StartupTrace.Mark("parcelas y vegetación");
            try { Placement.PlotVegetationClear.Tick(); }
            catch (Exception ex) { LogErrorOnce("PlotVegetationClear.Tick", ex); }

            try { Plots.VanillaPlotHider.Tick(); }
            catch (Exception ex) { LogErrorOnce("VanillaPlotHider.Tick", ex); }

            try { Placement.RealPlotFactory.CheckLinks(); }
            catch (Exception ex) { LogErrorOnce("Plots.CheckLinks",ex); }
            try { Placement.PlortCollectorDriver.Update(); }
            catch (Exception ex) { LogErrorOnce("PlortCollectorDriver.Update", ex); }

            try { Placement.SceneArtifactCleanup.Tick(); }
            catch (Exception ex) { LogErrorOnce("SceneArtifactCleanup.Tick", ex); }

            try { Placement.SlimeFeederDriver.Update(); }
            catch (Exception ex) { LogErrorOnce("SlimeFeederDriver.Update", ex); }

            try { Placement.GardenDriver.Update(); }
            catch (Exception ex) { LogErrorOnce("GardenDriver.Update", ex); }
            try { SceneBuilder.SceneFinish.Tick(); }
            catch (Exception ex) { LogErrorOnce("Appearance",ex); }
            try { SceneBuilder.SurfaceGrass.Tick(); }
            catch (Exception ex) { LogErrorOnce("SurfaceGrass.Tick", ex); }

            try { SceneBuilder.NaturalNodes.Tick(); }
            catch(Exception e){LogErrorOnce("NaturalNodes",e);}
            try { SceneBuilder.SceneCropHarvest.Tick(); }
            catch (Exception ex) { LogErrorOnce("SceneCropHarvest.Tick", ex); }

            SaveData.StartupTrace.Mark("generadores");
            try { Spawners.SpawnerManager.Update(); }
            catch (Exception ex) { LogErrorOnce("SpawnerManager.Update", ex); }

            try { Spawners.SpawnerPlaceTool.UpdateNearby(); }
            catch (Exception ex) { LogErrorOnce("SpawnerPlaceTool.UpdateNearby", ex); }

            try { Spawners.SpawnerPlaceTool.Update(); }
            catch (Exception ex) { LogErrorOnce("SpawnerPlaceTool.Update", ex); }

            // Completar en el hilo del juego la lectura de las expansiones locales.
            try { Marketplace.AsyncTaskQueue.Pump(); }
            catch (Exception ex) { LogErrorOnce("AsyncTaskQueue.Pump", ex); }

            try { Placement.UndoStack.Update(); }
            catch (Exception ex) { LogErrorOnce("UndoStack.Update", ex); }

            try { Placement.PlacementManager.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("PlacementManager.UpdateStatic", ex); }

            try { Placement.FloorBuilder.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("FloorBuilder.UpdateStatic", ex); }

            try { Placement.PrefabTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("PrefabTool.UpdateStatic", ex); }

            try { SceneBuilder.SceneBuilderTool.CheckGlobalHotkey(); }
            catch (Exception ex) { LogErrorOnce("SceneBuilderTool.CheckGlobalHotkey", ex); }

            // (Se quitaron las teclas de prueba F7 [ramp extremo] y F8 [forzar cosecha]: eran para depurar,
            //  ensuciaban el log y se disparaban sin querer. Los jardines ya funcionan solos por el reloj.)

            try { SceneBuilder.SceneBuilderTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("SceneBuilderTool.UpdateStatic", ex); }

            SceneBuilder.SceneSolidTool.Tick();

            try { Placement.FreeDrawTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("FreeDrawTool.UpdateStatic", ex); }

            try { Placement.PolygonTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("PolygonTool.UpdateStatic", ex); }

            try { Placement.RemoveTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("RemoveTool.UpdateStatic", ex); }

            try { Houses.HouseInteraction.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("HouseInteraction.UpdateStatic", ex); }

            try { UI.PlotsMenuUI.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("PlotsMenuUI.UpdateStatic", ex); }

            try { PaintTool.UpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("PaintTool.UpdateStatic", ex); }

            SaveData.StartupTrace.Mark("restauración de parcelas");
            try { long __t = System.Diagnostics.Stopwatch.GetTimestamp(); Plots.PlotData.UpdateRetry(); ReportPerf("PlotData.UpdateRetry", __t); }
            catch (Exception ex) { Instance?.LoggerInstance.Error($"[UpdateRetry] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"); }

            try
            {
                if (Placement.RealPlotFactory.ContextReady())
                    _ranchWasActive = true;
            }
            catch { }

            // Va ANTES de la captura periodica: si justo cambiaste de zona, lo que interesa es guardar
            // ya, no dentro de un segundo y medio.
            SaveData.StartupTrace.Mark("expansiones y zona");
            if (ranchReady)
            {
                try { Patches.GamePatches.EnableExpansionRoutes(); }
                catch (Exception ex) { LogErrorOnce("DroneRoutes.Ready",ex); }
            }
            try { AreaMaps.ExpansionDiscovery.Tick(); }
            catch (Exception ex) { LogErrorOnce("ExpansionDiscovery", ex); }

            try { Plots.ZoneChangeWatcher.Tick(); }
            catch (Exception ex) { LogErrorOnce("ZoneChangeWatcher.Tick", ex); }

            try { long __t = System.Diagnostics.Stopwatch.GetTimestamp(); Plots.PlotData.UpdateContentCapture(); ReportPerf("PlotData.ContentCapture", __t); }
            catch (Exception ex) { Instance?.LoggerInstance.Error($"[ContentCapture] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"); }

            SaveData.StartupTrace.Mark("modelos del mapa");
            try { long __t = System.Diagnostics.Stopwatch.GetTimestamp(); SceneBuilder.SceneBuilderManager.UpdateRetry(); ReportPerf("SceneBuilder.UpdateRetry", __t); }
            catch (Exception ex) { LogErrorOnce("SceneBuilderManager.UpdateRetry", ex); }

            try { long __t = System.Diagnostics.Stopwatch.GetTimestamp(); UI.StructureManager.UpdateRetry(); ReportPerf("StructureManager.UpdateRetry", __t); }
            catch (Exception ex) { Instance?.LoggerInstance.Error($"[StructureRetry] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"); }

            try { SceneBuilder.SceneBuilderManager.ProcessMaintenance(); }
            catch (Exception ex) { LogErrorOnce("SceneBuilderManager.ProcessMaintenance", ex); }

            try { SaveData.ModDataManager.TickSceneSave(); }
            catch (Exception ex) { LogErrorOnce("ModDataManager.TickSceneSave", ex); }

            // Ejecutar acciones diferidas (creación de LandPlots reales en pasos).
            SaveData.StartupTrace.Mark("acciones diferidas");
            Deferred.Update();
            SaveData.StartupTrace.Mark("después de Update / Unity");
        }

        private bool _ranchWasActive;
        private bool _startedGameplay;

        // The title sequence loads several scenes without a ranch. No save, scene
        // cleanup, gameplay HUD or simulation work belongs to that sequence.
        private bool HasStartedGameplay()
        {
            if (_startedGameplay) return true;
            try
            {
                if (!Placement.RealPlotFactory.ContextReady() || Il2Cpp.SceneContext.Instance?.GameModel == null)
                    return false;
                _startedGameplay = true;
            }
            catch (Exception e) { LogErrorOnce("Startup.Context", e); }
            return _startedGameplay;
        }

        /// <summary>Vacía ABSOLUTAMENTE TODO el estado en memoria del mod (plots, estructuras, terrenos,
        /// polígonos, registro, luces, materiales) y fuerza recargar desde disco. Se llama al DETECTAR cambio de
        /// partida y al volver al menú → una partida nueva/distinta arranca 100% limpia.</summary>
        internal static void WipeAllModState()
        {
            try { Plots.PlotData.DestroyAndClearAll(); } catch { }
            try { UI.StructureManager.DestroyAndClearAll(); } catch { }
            try { SceneBuilder.SceneBuilderManager.DestroyAndClearAll(); } catch { }
            try { Placement.FreeDrawTool.DestroyAndClearAll(); } catch { }
            try { Placement.PolygonTool.DestroyAndClearAll(); } catch { }
            try { Placement.CorralRegistrationHelper.ClearRegistrationState(); } catch { }
            try { Placement.StructureLightHelper.Reset(); } catch { }
            try { Placement.GardenDriver.Reset(); } catch { }
            // Las referencias del boton manual son por instancia de recolector: al cambiar de partida
            // apuntan a objetos de la partida anterior.
            try { Placement.PlortCollectorHelper.ResetManualTracking(); } catch { }
            try { Placement.PlotVegetationClear.Reset(); } catch { }
            try { Placement.GrassHider.Reset(); } catch { }
            try { Placement.GrassFlatten.Reset(); } catch { }
            try { Placement.NeighbourIndex.Reset(); } catch { }

            // La musica de zona toca ASSETS del juego, no datos de la partida. Si no se revierte, otra
            // partida -- o el juego sin el mod -- sonaria distinto sin ninguna explicacion.
            try { Music.ZoneMusicOverride.RevertAll(); } catch { }
            try { Music.ZoneMusicCatalog.Clear(); } catch { }
            try { Music.GameMusicCatalog.Clear(); } catch { }
            try { Music.CustomAudioLibrary.Reset(); } catch { }
            try { Music.MusicApplier.Reset(); } catch { }
            try { Music.ZoneBoundsOverlay.Reset(); } catch { }
            try { Plots.ZoneChangeWatcher.Reset(); } catch { }
            try { Spawners.SpawnerManager.Reset(); } catch { }
            try { Spawners.SpawnerPlaceTool.Cancel(); } catch { }
            try { if (SceneBuilder.SectionStampTool.Active) SceneBuilder.SectionStampTool.Cancel(); } catch { }
            try { UI.GameInputBlock.ReleaseAll(); } catch { }
            try { Placement.UndoStack.Clear(); } catch { }
            try { Placement.PlacementManager.ResetLitTemplates(); } catch { }
            try { Placement.PlacementManager.ClearSharedMaterialCache(); } catch { }
            try { SceneBuilder.OwnedAssetCache.Limpiar(); } catch { }
            try { SceneBuilder.PlacedCellStreamer.Clear(); } catch { }
            try { UI.CursorGuard.ForceRelease(); } catch { }
            try { Plots.PlotData.ResetLoadState(); } catch { }      // _dataLoaded=false → recarga del slot nuevo
            try { SaveData.ModDataManager.ClearSlot(); } catch { }   // fuerza re-resolución del slot correcto
        }

        private static float _hintUntil = -1f;
        private static bool _hintChecked;
        private static void DrawFirstRunHint()
        {
            if (!_hintChecked)
            {
                _hintChecked = true;
                try
                {
                    if (PlayerPrefs.GetInt("scs_hint_f5", 0) == 0)
                    {
                        PlayerPrefs.SetInt("scs_hint_f5", 1);
                        PlayerPrefs.Save();
                        _hintUntil = Time.realtimeSinceStartup + 8f;
                    }
                }
                catch { }
            }
            if (_hintUntil < 0f || Time.realtimeSinceStartup > _hintUntil) return;
            float w = Mathf.Min(560f, Screen.width - 40f);
            var r = new Rect((Screen.width - w) * 0.5f, 18f, w, 36f);
            GUI.color = new Color(0.08f, 0.08f, 0.12f, 0.88f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var st = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold };
            st.normal.textColor = new Color(0.96f, 0.92f, 0.82f);
            GUI.Label(r, Loc.T("hint_f5_once"), st);
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (Quitting) return;
            try
            {
                if (!HasStartedGameplay() || SceneBuilder.NativeSceneLoader.OnLoaded(sceneName)) return;
                bool ready = Placement.RealPlotFactory.ContextReady();
                if (!_ranchWasActive && !ready) return;
                if (_ranchWasActive)
                    Plots.PlotData.FlushAllContentToModData();

                _ranchWasActive = ready;

                // Red de seguridad: si al cambiar de escena quedamos fuera de la partida (menú principal), el
                // cursor SIEMPRE se libera. Fue el bug que dejó la 2.0 sin poder clickear en el menú.
                try { UI.CursorGuard.ReleaseIfOutsideGameplay(); } catch { }

                Placement.RealPlotFactory.ResetRoots();
                Placement.SceneArtifactCleanup.OnSceneLoaded();
                SceneBuilder.ConsumableCatalog.SceneChanged();
                if(sceneName?.StartsWith("zone",StringComparison.OrdinalIgnoreCase)==true)
                    CustomSlimes.WorldMapLayer.Dirty();
                SceneBuilder.SceneModelLibrary.MarkDirty();   // re-escanear: pudo streamear una zona nueva

                // Reset COMPLETO sólo al volver al MENÚ (no estamos en rancho). Acá sí limpiamos TODO el estado
                // del mod y marcamos para recargar desde disco en la próxima partida. CLAVE anti-contaminación
                // entre saves: vaciar TODOS los registros estáticos (no solo los plots), si no las estructuras/
                // terrenos/polígonos de la partida anterior quedaban en memoria y se respawneaban + guardaban en
                // la partida nueva.
                if (!ready)
                {
                    _activeSlot = null;
                    CustomSlimes.RanchScreen.BuildOverlay.Reset();
                    try { CustomSlimes.WorldWeather.Reset(); } catch(Exception ex) { LogErrorOnce("Clima.Reset",ex); }
                    CustomSlimes.SpeciesRuntime.Clear();
                    CustomSlimes.RanchNavigation.Reset();
                    // SALIR AL MENÚ = autosave de salida: forzar el guardado a disco ANTES de limpiar el estado.
                    // Garantiza que lo construido (estructuras/plots/trazos) quede en el archivo del slot aunque
                    // el último Save haya sido bloqueado por el cooldown. (El hook del guardado del juego ya
                    // capturó el contenido fresco con el rancho cargado.)
                    try { Plots.PlotData.CaptureAndForceSave(); } catch { }

                    Plots.PlotData.ResetLinksForSceneChange();
                    Plots.PlotData.ResetLoadState();                  // vacía allPlots
                    UI.StructureManager.DestroyAndClearAll();         // vacía _placed (antes solo nuleaba links)
                    SceneBuilder.SceneBuilderManager.DestroyAndClearAll();  // modelos de escena colocados
                    Placement.FreeDrawTool.DestroyAndClearAll();      // vacía trazos (terrenos irregulares/pintura)
                    Placement.PolygonTool.DestroyAndClearAll();       // vacía polígonos
                    Placement.StructureLightHelper.Reset();
                    Placement.GardenDriver.Reset();
                    Placement.PlotVegetationClear.Reset();
                    Placement.GrassHider.Reset();
                    Placement.GrassFlatten.Reset();
                    Spawners.SpawnerManager.Reset();
                    Spawners.SpawnerPlaceTool.Cancel();
                    Placement.UndoStack.Clear();
                    SaveData.ModDataManager.ClearSlot();

                    // Materiales: AHORA sí se pueden destruir (las estructuras ya no existen) → libera memoria y
                    // re-captura el template Lit limpio para la próxima partida. (Durante el juego NO se tocan.)
                    Placement.PlacementManager.ResetLitTemplates();
                    Placement.PlacementManager.ClearSharedMaterialCache();
                }
            }
            catch (Exception ex) { LogErrorOnce("OnSceneWasLoaded", ex); }
        }

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
        {
            if (Quitting || !_startedGameplay) return;
            try
            {
                if (SceneBuilder.NativeSceneLoader.UnloadingTemporaryScene(sceneName)) return;
                // Solo GUARDAR. NO limpiar/recargar acá: al MORIR el juego descarga/recarga sub-escenas y
                // esto disparaba allPlots.Clear()+re-lectura+re-spawn de TODO = hiper lag + luces duplicadas
                // (flicker). El reset real va sólo al volver al MENÚ (arriba, en OnSceneWasLoaded).
                Plots.PlotData.FlushAllContentToModData();
            }
            catch (Exception ex) { LogErrorOnce("OnSceneWasUnloaded", ex); }
        }

        public override void OnLateUpdate()
        {
            if (Quitting || !_startedGameplay) return;
            SaveData.StartupTrace.Mark("mapa y HUD");
            try { UpdateOverlay(); }
            finally { SaveData.StartupTrace.Mark("después del HUD / Unity"); }
        }

        private void UpdateOverlay()
        {
            try { SceneBuilder.SurfaceGrass.Draw(); }
            catch (Exception ex) { LogErrorOnce("SurfaceGrass.Draw",ex); }
            try { CustomSlimes.WorldMapLayer.Tick(); }
            catch(Exception e){ LogErrorOnce("WorldMap",e);try{CustomSlimes.WorldMapLayer.Close();}catch{} }
            CustomSlimes.WorldSky.LateClouds();
            try { Spawners.SpawnerPlaceTool.LateMarkers(CustomSlimes.RanchNavigation.Active || _resumeSkip>0); }
            catch(Exception ex){ Spawners.SpawnerMarkerLayer.Reset(); LogErrorOnce("SpawnerMarkers",ex); }
            try { CustomSlimes.RanchScreen.BuildOverlay.Tick(); }
            catch(Exception ex){ LogErrorOnce("BuildOverlay",ex);CustomSlimes.RanchScreen.BuildOverlay.Reset(); }
            if (CustomSlimes.RanchNavigation.Active) return;
            // Mismo skip que OnUpdate: unos frames tras reanudar no tocamos nada del mod (resume fluido).
            if (_resumeSkip > 0) { _resumeSkip--; return; }



            try { Gadgets.GadgetEditor.OnLateUpdateStatic(); }
            catch (Exception ex) { LogErrorOnce("GadgetEditor.OnLateUpdateStatic", ex); }
        }

        public override void OnGUI()
        {
            if (Quitting || !_startedGameplay) return;
            if (!SaveData.StartupTrace.Active) { DrawHud(); return; }
            SaveData.StartupTrace.Mark("dibujando GUI");
            try { DrawHud(); }
            finally { SaveData.StartupTrace.Mark("después de GUI / Unity"); }
        }

        private void DrawHud()
        {
            SceneBuilder.BoxSelection.Draw();
            if (CustomSlimes.RanchNavigation.Active) return;
            try{CustomSlimes.RainEffects.Lens();}catch(Exception e){LogErrorOnce("Rain.Lens",e);}
            // Saltar toda la UI del mod mientras el juego está en pausa (escape abierto)
            // o en el primer frame tras reanudar (cursor/input del juego vulnerable).
            try { if (UnityEngine.Time.timeScale == 0f || _resumeSkip > 0) return; } catch { }

            // Los limites de zona van PRIMERO: son lineas de fondo, y dibujarlas despues taparia los
            // menus y las miras que van encima.
            try { Music.ZoneBoundsOverlay.Draw(); }
            catch (Exception ex) { LogErrorOnce("ZoneBoundsOverlay.Draw", ex); }

            try { Placement.PlacementManager.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("PlacementManager.OnGUIStatic", ex); }

            try { Placement.FloorBuilder.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("FloorBuilder.OnGUIStatic", ex); }

            try { Placement.PrefabTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("PrefabTool.OnGUIStatic", ex); }

            try { SceneBuilder.SceneBuilderTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("SceneBuilderTool.OnGUIStatic", ex); }



            try { SceneBuilder.SectionStampTool.OnGUI(); }
            catch (Exception ex) { LogErrorOnce("SectionStampTool.OnGUI", ex); }

            try { DrawFirstRunHint(); }
            catch (Exception ex) { LogErrorOnce("FirstRunHint", ex); }


            try { Spawners.SpawnerPlaceTool.OnGUI(); }
            catch (Exception ex) { LogErrorOnce("SpawnerPlaceTool.OnGUI", ex); }

            // El puntero del mando va al final: tiene que dibujarse POR ENCIMA de todos los menus.
            try { UI.VirtualCursor.OnGUI(); }
            catch (Exception ex) { LogErrorOnce("VirtualCursor.OnGUI", ex); }



            try { Placement.FreeDrawTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("FreeDrawTool.OnGUIStatic", ex); }

            try { Placement.PolygonTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("PolygonTool.OnGUIStatic", ex); }

            try { Placement.RemoveTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("RemoveTool.OnGUIStatic", ex); }

            try { Houses.HouseInteraction.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("HouseInteraction.OnGUIStatic", ex); }



#if WORLDS_ONLY
            try { UI.PlotsMenuUI.OnGUIStatic(); } catch(Exception ex){ LogErrorOnce("WorldsOnly.Menu",ex); }
#endif
            try { Gadgets.GadgetPlacementHelper.DrawHud(); }
            catch (Exception ex) { LogErrorOnce("GadgetPlacementHelper.DrawHud", ex); }

            try { Gadgets.GadgetEditor.DrawHud(); }
            catch (Exception ex) { LogErrorOnce("GadgetEditor.DrawHud", ex); }

            try { PaintTool.OnGUIStatic(); }
            catch (Exception ex) { LogErrorOnce("PaintTool.OnGUIStatic", ex); }
        }

        static void BeginShutdown() => Quitting = true;
        private bool quitFlushed;
        public override void OnApplicationQuit()
        {
            BeginShutdown();
            if (quitFlushed || !_startedGameplay) return;
            quitFlushed = true;
            try { Plots.PlotData.FlushAllContentToModData(); }
            catch (Exception ex) { LogErrorOnce("ContentCapture.OnQuit", ex); }
            try { SaveData.ModDataManager.FlushBeforeQuit(); }
            catch (Exception ex) { LogErrorOnce("ModDataManager.FlushBeforeQuit", ex); }
            try { CustomSlimes.WorldWeather.Reset(); }
            catch (Exception ex) { LogErrorOnce("Weather.OnQuit", ex); }
            try { SceneBuilder.SurfaceGrass.Reset(); }
            catch (Exception ex) { LogErrorOnce("SurfaceGrass.OnQuit", ex); }
        }

        /// <summary>
        /// Logs an exception exactly once (keyed by location + message) so that a per-frame
        /// failure in OnUpdate/OnGUI surfaces in the MelonLoader log instead of being swallowed,
        /// without flooding the console. This is the primary diagnostic for stripped IL2CPP APIs.
        /// </summary>
        public static void LogInfo(string msg)
        {
            if(msg==null)return;
            if((msg.StartsWith("[Garden] COSECHA") || msg.StartsWith("[Spawner] nació") ||
                msg.StartsWith("[Catalog]") || msg.StartsWith("[Pasto]") ||
                msg.StartsWith("[Prism]") || msg.StartsWith("[VanillaPrep] RanchMetadata prep:") ||
                msg.StartsWith("[VanillaPrep] restaurados") || msg.StartsWith("[SpwGUI] marcador") ||
                msg.StartsWith("[NativeScenes] Cargando") || (msg.StartsWith("[NativeScenes] zone") && msg.Contains("/")))
                && !ModDiagnostics.Enabled)return;
            try { Instance?.LoggerInstance.Msg(BuilderLog.Text(msg)); } catch { }
        }

        // Perfilador liviano: DESACTIVADO (ya diagnosticamos el lag). Se deja el método como no-op para no
        // ensuciar la consola; reactivar subiendo _perfEnabled si hace falta volver a medir.
        private static readonly bool _perfEnabled = false;
        private static float _perfNextLog;
        public static void ReportPerf(string name, long startTicks)
        {
            if (_perfEnabled)   // (if envuelto en vez de early-return para no marcar "código inaccesible")
            {
                try
                {
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (ms >= 20.0 && Time.realtimeSinceStartup >= _perfNextLog)
                    {
                        _perfNextLog = Time.realtimeSinceStartup + 1.5f;
                        Instance?.LoggerInstance.Msg($"[Perf] {name}: {ms:0.0} ms");
                    }
                }
                catch { }
            }
        }

        public static void LogErrorOnce(string where, Exception ex)
        {
            string key = where + ":" + ex.Message;
            if (!_loggedErrors.Add(key)) return;
            Instance?.LoggerInstance.Error($"[{where}] {ex}");
        }
        private static void DumpZoneIds()
        {
            try
            {
                Instance?.LoggerInstance.Msg("──── Dump de IDs de zonas/terrenos ────");

                var flags = Il2CppSystem.Reflection.BindingFlags.Public | Il2CppSystem.Reflection.BindingFlags.NonPublic | Il2CppSystem.Reflection.BindingFlags.Instance;

                try
                {
                    var pzt = UnityEngine.Object.FindObjectOfType<Il2Cpp.PlayerZoneTracker>();
                    if (pzt != null)
                    {
                        var t = pzt.GetIl2CppType();
                        var gcz = t.GetMethod("GetCurrentZone");
                        if (gcz != null)
                        {
                            var zoneObj = gcz.Invoke(pzt, null);
                            string zoneStr = zoneObj?.ToString() ?? "null";
                            Instance?.LoggerInstance.Msg($"GetCurrentZone() = '{zoneStr}'");
                            if (zoneObj != null)
                            {
                                string refId = GetStringProperty(zoneObj, "ReferenceId");
                                Instance?.LoggerInstance.Msg($"  → ReferenceId = '{refId}'");
                            }
                        }

                        var fLast = t.GetField("_lastNotNullZone", flags);
                        if (fLast != null)
                        {
                            var zoneObj = fLast.GetValue(pzt);
                            if (zoneObj != null)
                            {
                                string refId = GetStringProperty(zoneObj, "ReferenceId");
                                Instance?.LoggerInstance.Msg($"_lastNotNullZone.ReferenceId = '{refId}'");
                            }
                        }
                    }
                }
                catch (Exception ex) { Instance?.LoggerInstance.Msg($"  PZT error: {ex.Message}"); }

                Instance?.LoggerInstance.Msg("──── fin dump ────");
            }
            catch (Exception ex) { Instance?.LoggerInstance.Error($"[DumpZones] {ex}"); }
        }

        private static string GetStringProperty(object obj, string propName)
        {
            try
            {
                var il2cppObj = obj as Il2CppSystem.Object;
                if (il2cppObj == null) return "(not Il2Cpp)";
                var getter = il2cppObj.GetIl2CppType().GetMethod("get_" + propName);
                if (getter == null) return "(no getter)";
                var result = getter.Invoke(il2cppObj, null);
                if (result == null) return "null";
                var il2cppStr = result as Il2CppSystem.String;
                if (il2cppStr != null) return (string)il2cppStr;
                return result.ToString();
            }
            catch (Exception ex) { return $"(error: {ex.Message})"; }
        }
    }
}
