---
systems: [hud-front-end, camera-lighting, audio, tooling-process, data-formats]
---
# Flame catalogue: stability, network, improvements, features and tools

One row for each change that is neither a DK2 bug nor a gameplay change. How to read it and the counts are in
[flame-catalogue.md](flame-catalogue.md). Nothing here was checked in DKII.EXE, so every "before" is Flame's claim
(evidence: "Flame says"), and none matches one of our defects. Flame sources are at its commit `033726e`.
"Same" in the last column compares our remake with DK2, not with Flame.

## Stability and compatibility

| Entry | Change | What the player notices | State in Flame | Flame source | Our remake |
|---|---|---|---|---|---|
| FL-023 | Runs on modern Windows | The Windows version check accepts newer systems. | on | `modern_windows_support`, `src/dkii_exe_functions.cpp:23`; `aff1870` | does not apply |
| FL-024 | Home folder is where the game was started | The game looks for its files in the working folder. | on | `use_cwd_as_dk2_home_dir`, `src/dk2/resources/MyResources.cpp:128` | does not apply |
| FL-025 | Message when the game is already running | A second start says why it stops. | on | `notify_another_instance_is_running`, `src/main.cpp:233` | not checked |
| FL-026 | Start errors are shown | A failed start gives its reason. | on | `print_game_start_errors`, `src/dk2/components/CGameComponent.cpp:47`; `46e5b0c` | not checked |
| FL-027 | 32-bit colour, depth and textures | All three are forced on. | on | `force_32bit_everything`, `src/dk2/dk2_command_line.cpp:678`; `6758486` | does not apply |
| FL-028 | Mouse no longer read through DirectInput | Mouse input comes from ordinary window messages. | on | `replace_mouse_dinput_to_user32`, `src/dk2/engine/CWindowTest.cpp:83`; v240928 | does not apply |
| FL-029 | Keys released on Alt+Tab | Keys held while leaving the window no longer stay pressed. | on | `fix_keyboard_state_on_alt_tab`, `src/dk2/engine/CWindowTest.cpp:85` | not checked |
| FL-030 | Window comes to the front at start | The game window opens above others. | on | `bring_to_foreground`, `src/patches/micro_patches.cpp:110` | does not apply |
| FL-031 | Waiting loops give up processor time | Loops that only wait now let other threads run. | on | `while_without_syscall_fix`, `src/dkii_exe_functions.cpp:81`; `b90a380` | does not apply |
| FL-032 | Missing texture gets a stand-in | A texture that fails to load is replaced by a marker picture instead of crashing. | on | `null_surf_fix`, `src/dk2/surface/surface_functions.cpp:20`; `64fa5f5`; v250424 | not checked |
| FL-033 | Long save path and exit list stay in bounds | Two writes past the end of a fixed buffer are stopped. | on | `buffer_overrun_fix`, `src/dk2/components/CGameComponent.cpp:98`, `src/dkii_exe_functions.cpp:114`; `4773623` | does not apply |
| FL-034 | System memory heap | The game's own memory heap is replaced by that of Windows. | on | `src/patches/replace_heap.cpp`; `4773623` | does not apply |
| FL-035 | One processor core | The game stays on one core also without the GOG patch. | on | `flame:single-core`, `src/patches/flame_main.cpp:45`; `0b73c8b`; v250424 | does not apply |
| FL-036 | Windowed mode on Intel graphics | A crash in windowed mode is gone. | on | `a6848e1`; v241015 | does not apply |
| FL-037 | Extra checks in drawing and events | Missing rooms, missing locks and too many corners no longer crash the drawing code. | on | `src/dk2/CBridge.cpp:71`, `src/dk2/engine/WinEventHandlers.cpp:314`, `src/dk2/engine/scene/build_triangles.cpp:146` | does not apply |
| FL-038 | Wine support | Sets Wine up by itself and avoids a freeze in possession. Issue 136 reports an endless loop at the title. | on | `src/patches/wine_support.cpp:120`; `b0f53b7`, `f6e2a3d`; v260206; issue 16 | does not apply |
| FL-039 | GOG patch built in, with a switch | Flame carries its own copy of the GOG patch: smoother edges, resolution scaling, vertical sync, real full screen, CPU idle, one core, memory protection off, window behaviour. | on | `src/gog_patch_dll/gog_cfg.cpp:36-107`, switch at `gog_patch.cpp:11`; `d101f59`, `2c09b56`; v250901 | does not apply |
| FL-040 | Screen resolution list built correctly | The list of resolutions is made properly. | on | `1a3ed15` | does not apply |

## Multiplayer and network

| Entry | Change | What the player notices | State in Flame | Flame source | Our remake |
|---|---|---|---|---|---|
| FL-010 | Right network card for LAN play | DK2 announces the first address it finds on a PC with several connections. Flame picks the best match, or one set by hand. | on | `multi_interface_fix`, `flame:myip`, `src/patches/micro_patches.cpp:183-257`; `7fdc909`; v250201 | not built |
| FL-041 | Chat cannot read past its buffer | A long chat line can crash DK2, says Flame. | on | `fix_chat_buffer_invalid_memory_access`, `src/dk2/CDefaultPlayerInterface.cpp:163`; `a6848e1`; v241015. DK2 `0x00409E30`, recorded, not read for this | not built |
| FL-042 | Port field takes five digits | DK2 takes four, so high ports cannot be typed. | on | `max_host_port_number_fix`, `src/dk2/button/CTextInput.cpp:26`; `6082568`; v241015 | not built |
| FL-043 | Reason shown for an unusable lobby | The player sees why a game cannot be joined. | on | `display_incompatible_reason`, `src/dk2/components/CFrontEndComponent.cpp:694`; `8ad7ac2`; v250901 | not built |
| FL-044 | Network library rewritten | DK2's network DLL is replaced by Flame's own version. | on | `src/dk2/WeaNetR.cpp`; `97e3688`, `a7453a1`; v250201, v250901 | not built |
| FL-045 | Start straight into a network game | A start option hosts or joins by itself. | off | `flame:auto-network`, `src/patches/auto_network.cpp:144`; `93e04ef`; v250901 | not built |
| FL-046 | Mode for playing with unpatched DK2 | Switches off the changes that would put two games out of step: FL-001, 002, 005, 007, 008 and 011. | off | `src/patches/original_compatible.cpp:14-53`; `72701df`; v250201 | does not apply |
| FL-047 | Network list text stays in bounds | Long fields no longer overflow the list. | release only, no source | notes of v261102-test2 | not built |

## Improvements

| Entry | Change | What the player notices | State in Flame | Flame source | Our remake |
|---|---|---|---|---|---|
| FL-048 | WASD moves the camera | Default keys are WASD, with Q and E to rotate. DK2 uses the arrow keys, as ours does (`src/DK2.Data/Settings/GameKeyBinding.cs:93`). | on | `use_wasd_by_default_patch`, `src/dk2/PlayerCfg.cpp:197-202`; `8b9309a`; v240928 | same as DK2 |
| FL-049 | Camera zooms further | The zoom limits are wider. | on | `increase_zoom_level`, `src/dk2/CCamera.cpp:13`; `617d92a`; v241015. DK2 `0x00449CA0`, recorded, not read for this | not checked |
| FL-050 | Mouse wheel zooms | The wheel zooms the dungeon view. Ours reads the wheel too (`godot/DK2.Godot/InGameHud.cs:1864`). | on | `src/patches/use_wheel_to_zoom.cpp:11`; `6082568`; v240928 | differs in another way |
| FL-051 | Mouse rotates, zooms and looks round | The mouse turns and zooms the camera and steers in possession. | on | `4ea67db`, `230ca9b`; v250901 | not checked |
| FL-052 | Short title screen | The title waits 0.6 seconds and can be skipped. | on | `skippable_title_screen`, `src/dk2/components/CFrontEndComponent.cpp:55`; `6758486` | not checked |
| FL-053 | System pointer hidden in the window | Only the game's hand is seen. Ours hides it too (`godot/DK2.Godot/ClassicHandCursor.cs:133`). | on | `hide_mouse_cursor_in_window`, `src/dk2/engine/CWindowTest.cpp:116`; `5b627d6` | differs in another way |
| FL-054 | Large resolutions | Internal tables are large enough for 4K. | on | `src/patches/big_resolution_fix/`; `607f65e`, `4773623`; v251119; issue 46; first made by the Ember project | not checked |
| FL-055 | Fixed menu and game resolution | Two settings force a resolution. | off | `flame:menu-res`, `flame:game-res`, `src/patches/big_resolution_fix/screen_resolution.cpp:16`; `d97551b` | not checked |
| FL-056 | Limit on updates per second | Keeps fast monitors from driving the game loop too hard. | on, 60 | `flame:limit-tps`, `src/patches/limit_tps.cpp:18`; `64ddf0c`; v250901 | not checked |
| FL-057 | Window place and size remembered | The window returns where it was. `flame:no-initial-size` turns off the first size. | on | `src/patches/remember_window_location_and_size.cpp:10`; `46e5b0c` | not checked |
| FL-058 | No edge scrolling in windowed mode | The pointer at the edge does not move the camera. | off | `control_windowed_mode`, `src/dk2/CDefaultPlayerInterface.cpp:48`; `913643b` | not checked |
| FL-059 | Settings in a file, some defaults raised | Settings leave the registry for one file, and the first resolution is 1024x768, not 800x600. Ours has its own file (`src/DK2.Data/Settings/GameSettingsFile.cs`). | on | `src/patches/registry_to_config.cpp`; `d97551b`; v250424 | differs in another way |
| FL-060 | Progress kept with the saves | Campaign progress sits in the save folder, so cloud saves include it. | on | `src/patches/registry_to_config.cpp:569`; `b0f53b7`; v251119 | not checked |
| FL-061 | Faster loading with a progress window | Resources are read faster, and a window shows how far it is. | on | `f317b95`, `3682bc8`; v251119 | not checked |
| FL-062 | Flame version on screen | The version line names Flame. | on | `src/patches/game_version_patch.cpp:9`; `4ea67db` | does not apply |
| FL-063 | Widescreen panels and fonts | Panels and menus scale evenly and the fonts are found. | release only, no source | notes of v261102-test2; issue 89 | not checked |
| FL-064 | Campaign briefing text is shown | Missing briefing text is back, and a crash on exit is gone. The notes do not say whether unpatched DK2 has either fault. | release only, no source | notes of v261102-test2 | not checked |

## New features

| Entry | Change | What the player notices | State in Flame | Flame source | Our remake |
|---|---|---|---|---|---|
| FL-009 | Autosave | Saves every 5 minutes and keeps the last 3. Both numbers are on the save page; 0 minutes turns it off. Issue 133 reports a crash after loading one. | on | `flame:autosave`, `flame:keep-last-autosaves`, `src/patches/gui/game/esc_options/btn_autosave.cpp:16-31`; `94aa6d6`; v250901 | not built |
| FL-065 | Welcome window | A window with the settings opens before the game; `flame:skip-launcher` skips it. Ours has its own launcher (`godot/DK2.Godot/Launcher/`). | on | `src/patches/welcome_window/`; `f317b95`; v251119 | differs in another way |
| FL-066 | Folders that replace game files | The game looks in chosen folders first, so the original files stay untouched. | on | `flame:alt-resources`, `src/patches/alternative_resources.cpp:16`; `89fcb13`; v251130 | not checked |
| FL-067 | Windowed mode | Runs the game in a window; some GOG options then stop working. | off | `flame:windowed`, `src/patches/flame_main.cpp:40`; `3b69017`; v241015 | not checked |
| FL-068 | Map chosen in advance | A start setting picks the skirmish or network map. | off | `flame:preselected-map`, `src/patches/preselected_map.cpp:13`; `4502e55` | not checked |
| FL-069 | Custom campaign menu | An extra page for fan-made campaigns; issue 49 is still open. | off, unfinished | `src/patches/gui/main/single_player/win_custom_campaign.cpp:18` | not built |
| FL-070 | OpenGL drawing | A second drawing engine, left out of normal builds. | off, unfinished | `DK2_OPENGL`, `CMakeLists.txt:13`; `033726e` | does not apply |
| FL-071 | Launcher starts custom maps | The launcher lists maps, with a search. | release only, no source | notes of v261102-test2 | not checked |

## Developer tools

| Entry | Change | What the player notices | State in Flame | Flame source | Our remake |
|---|---|---|---|---|---|
| FL-072 | Crash reports | A crash writes a report file. | on | `src/tools/bug_hunter.cpp:643`; `1b88005`; v240928 | not checked |
| FL-073 | Report on F12 | F12 writes what every thread is doing. | on | `src/tools/bug_hunter.cpp:692`; `1b88005`; v240928 | not checked |
| FL-074 | Log and console options | Extra log text and a console window. | off | `flame:console`, `src/patches/flame_main.cpp:35`, `src/patches/logging.cpp`; `72701df` | not checked |
| FL-075 | Network traffic dump | Writes the messages between players. | off | `src/patches/protocol_dump.cpp:564`; `b77cbf4` | does not apply |
| FL-076 | Wireframe view | Draws the world as lines; same key as the report. | on a key | `src/patches/show_wireframe.cpp:44`; first made by the Ember project | not checked |
| FL-077 | Inspect option | Debug overlay for the game's objects and pictures. | off | `flame:inspect`, `src/patches/inspect_tools.cpp:18`; `64fa5f5` | not checked |
| FL-078 | Memory checker | Catches writes past the end of a memory block. | off | `src/tools/memory_debug.cpp`; `d18163e` | does not apply |
| FL-079 | Level editor files | Corrected graphics for DK2's level editor. | separate download | `cae70bc`; v250201, removed from the source in `89fcb13`; issue 21 | does not apply |
