using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.View.Map;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ScreenSystem;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.State;
using Statecraft.UI;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// The player's side of the court:
    ///  - invitations ("the court of X was convened... [Enter the court] [Abstain]"), shown only on the free campaign map;
    ///  - the court screen (Gauntlet layer over the map screen, game paused and time locked while it is open);
    ///  - Court.ViewHotkey: reopen the latest case of the player's kingdom, read-only (or join the pending one).
    /// </summary>
    public static class CourtUi
    {
        private const string MovieName = "StatecraftCourt"; // = Module/GUI/Prefabs/StatecraftCourt.xml
        private const int LayerOrder = 310;

        private static readonly List<int> Queue = new List<int>();
        private static readonly List<int> ResultQueue = new List<int>();
        private static bool _inquiryOpen;
        private static GauntletLayer _layer;
        private static GauntletMovieIdentifier _movie;
        private static CourtVM _dataSource;
        private static ScreenBase _screen;
        private static bool _lockedTime;
        /// <summary>"Read the last case" chosen on the kingdom screen: open it once back on the map.</summary>
        private static bool _openLatestOnMap;

        public static bool IsOpen => _layer != null;
        public static bool IsShowing(CourtCase @case) => IsOpen && _dataSource?.Case == @case;

        internal static void Reset()
        {
            Close();
            Queue.Clear();
            ResultQueue.Clear();
            _inquiryOpen = false;
            _openLatestOnMap = false;
            CourtKingdomButton.Reset();
        }

        /// <summary>Shows the verdict in a window at the next free moment on the map (Court.ShowResult).</summary>
        public static void QueueResult(CourtCase @case)
        {
            if (@case == null || @case.Seen || ResultQueue.Contains(@case.Id)) return;
            ResultQueue.Add(@case.Id);
        }

        /// <summary>Asks the player to enter (first time) or to speak (his turn), at the next free moment on the map.</summary>
        public static void Invite(CourtCase @case)
        {
            if (@case == null || @case.PlayerAbstained || IsShowing(@case)) return;
            if (@case.PlayerInvited && @case.Awaiting == null) return;
            if (!Queue.Contains(@case.Id)) Queue.Add(@case.Id);
        }

        /// <summary>Every frame (SubModule.OnApplicationTick).</summary>
        public static void Tick()
        {
            try
            {
                if (IsOpen)
                {
                    if (ScreenManager.TopScreen != _screen) { Close(); return; }
                    if (_layer.Input.IsHotKeyReleased("Exit")) Close();
                    return;
                }
                if (Campaign.Current == null || !StatecraftConfig.IsLoaded) return;
                CourtKingdomButton.Tick();
                if (_openLatestOnMap && ScreenManager.TopScreen is MapScreen) { _openLatestOnMap = false; OpenLatest(); return; }
                if (HotkeyPressed())
                {
                    // A session waiting for the player opens directly; otherwise the court menu (accuse, petition, read).
                    if (PendingForPlayer() != null || !C.Enabled) OpenLatest();
                    else CourtMenu.ShowHub();
                    return;
                }
                if (_inquiryOpen || (Queue.Count == 0 && ResultQueue.Count == 0) || !MapIsFree()) return;
                if (Queue.Count > 0) ShowNextInvite(); // the player's turn comes before news
                else ShowNextResult();
            }
            catch (Exception ex)
            {
                ModLog.Error("Court UI: tick failed.", ex);
                Close();
            }
        }

        private static bool MapIsFree() =>
            ScreenManager.TopScreen is MapScreen && Campaign.Current.CurrentMenuContext == null && !PlayerEncounter.IsActive &&
            Campaign.Current.ConversationManager?.IsConversationInProgress != true && !InformationManager.IsAnyInquiryActive();

        private static void ShowNextInvite()
        {
            var state = StatecraftStateBehavior.Current;
            var id = Queue[0];
            Queue.RemoveAt(0);
            var @case = state?.Courts.FirstOrDefault(c => c.Id == id);
            if (@case == null || @case.Status != CourtStatus.Pending || @case.PlayerAbstained) return;

            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId)?.Name?.ToString() ?? "?";
            var first = !@case.PlayerInvited;
            @case.PlayerInvited = true;
            var role = CourtViewModelBase_Role(@case.PlayerRole, CourtService.IsPetition(@case));
            var subject = Subject(@case);
            var text = first
                ? $"{T("{=vi_ct_inv_body}A corte foi convocada.")}\n\n{subject}\n\n{T("{=vi_ct_inv_role}Você participa como")} {role}."
                : $"{T("{=vi_ct_inv_turn}A corte aguarda a sua fala.")}\n\n{subject}";
            _inquiryOpen = true;
            InformationManager.ShowInquiry(new InquiryData(
                $"{T("{=vi_ct_title}Corte de")} {kingdom}", text, true, true,
                T("{=vi_ct_enter}Entrar na corte"), T("{=vi_ct_abstain}Abster-me"),
                () => { _inquiryOpen = false; Open(@case); },
                () => { _inquiryOpen = false; CourtService.Abstain(@case); }), true);
        }

        private static void ShowNextResult()
        {
            var id = ResultQueue[0];
            ResultQueue.RemoveAt(0);
            var @case = StatecraftStateBehavior.Current?.Courts.FirstOrDefault(c => c.Id == id);
            if (@case == null || @case.Status != CourtStatus.Resolved || @case.Seen) return;
            @case.Seen = true;

            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId)?.Name?.ToString() ?? "?";
            _inquiryOpen = true;
            InformationManager.ShowInquiry(new InquiryData(
                $"{T("{=vi_ct_title}Corte de")} {kingdom} - {T("{=vi_ct_res_title}veredito")}", ResultText(@case), true, true,
                T("{=vi_ct_res_read}Ler a sessão"), T("{=vi_ct_res_close}Fechar"),
                () => { _inquiryOpen = false; Open(@case); },
                () => { _inquiryOpen = false; }), true);
        }

        /// <summary>One line: who accuses whom of what, or who asks how much for what.</summary>
        internal static string Subject(CourtCase @case)
        {
            if (CourtService.IsPetition(@case))
                return $"{CourtService.Name(@case.AccuserId)} {T("{=vi_ct_asks}pede")} {@case.AmountAsked:N0} {T("{=vi_ct_res_denars}denares")} {T("{=vi_ct_for}para")} {TargetPt(@case)}" +
                       (string.IsNullOrEmpty(@case.Charge) ? "." : $": {@case.Charge}");
            var charge = string.IsNullOrEmpty(@case.Charge) ? T("{=vi_ct_charge_soon}a acusação será lida na sessão") : @case.Charge;
            return $"{CourtService.Name(@case.AccuserId)} {T("{=vi_ct_inv_accuses}acusa")} {CourtService.Name(@case.DefendantId)}: {charge}";
        }

        /// <summary>"Moinho em Ilvia" / "obras em Ilvia".</summary>
        internal static string TargetPt(CourtCase @case)
        {
            var village = GameAccess.FindVillage(@case.VillageId)?.Name?.ToString() ?? @case.VillageId;
            var project = string.IsNullOrEmpty(@case.ProjectId) ? null : VillageProjectRegistry.Get(@case.ProjectId)?.Name?.ToString();
            return project == null ? $"{T("{=vi_ct_works}obras em")} {village}" : $"{project} {T("{=vi_ct_in}em")} {village}";
        }

        /// <summary>Verdict text plus the relation changes the speeches caused.</summary>
        internal static string ResultText(CourtCase @case)
        {
            if (@case.Status == CourtStatus.Archived) return $"{T("{=vi_ct_res_archived}Caso arquivado:")} {@case.Note}";
            var text = CourtService.IsPetition(@case) ? PetitionResultText(@case) : VerdictText(@case);
            if (@case.Effects.Count == 0) return text;
            return text + $"\n\n{T("{=vi_ct_res_effects}Reações na corte:")}\n" + string.Join("\n", @case.Effects.Select(e =>
                $"{CourtService.Name(e.FromHeroId)} → {CourtService.Name(e.ToHeroId)}: {e.Change:+0;-0}" + (string.IsNullOrEmpty(e.Why) ? "" : $" ({e.Why})")));
        }

        private static string VerdictText(CourtCase @case)
        {
            var defendant = CourtService.Name(@case.DefendantId);
            var convicted = @case.Verdict == CourtVote.Convict;
            var jurors = @case.Lines.Where(l => l.Role == CourtRole.Juror).ToList();
            var sb = new System.Text.StringBuilder();
            sb.Append($"{CourtService.Name(@case.AccuserId)} {T("{=vi_ct_inv_accuses}acusa")} {defendant}: {@case.Charge}\n\n");
            sb.Append($"{T("{=vi_ct_res_jury}Júri")}: {jurors.Count(v => v.Vote == CourtVote.Convict)} {T("{=vi_ct_res_conv}pela condenação")}, " +
                      $"{jurors.Count(v => v.Vote == CourtVote.Acquit)} {T("{=vi_ct_res_acq}pela absolvição")}, " +
                      $"{jurors.Count(v => v.Vote == CourtVote.Neutral)} {T("{=vi_ct_res_neu}neutros")}.\n\n");
            sb.Append(defendant).Append(' ').Append(convicted ? T("{=vi_ct_res_convicted}foi CONDENADO") : T("{=vi_ct_res_acquitted}foi ABSOLVIDO"));
            if (@case.Overruled) sb.Append(' ').Append(T("{=vi_ct_res_overruled}pelo governante, contra o júri"));
            sb.Append('.');
            if (convicted) sb.Append("\n").Append(PenaltyPt(@case));
            var ruling = @case.Lines.LastOrDefault(l => l.Role == CourtRole.Ruler && l.Part == CourtPart.Ruler);
            if (!string.IsNullOrWhiteSpace(ruling?.Text)) sb.Append($"\n\n{CourtService.Name(ruling.HeroId)}: \"{ruling.Text}\"");
            return sb.ToString();
        }

        private static string PetitionResultText(CourtCase @case)
        {
            var granted = @case.Verdict == CourtVote.Convict;
            var jurors = @case.Lines.Where(l => l.Role == CourtRole.Juror).ToList();
            var sb = new System.Text.StringBuilder();
            sb.Append(Subject(@case)).Append("\n\n");
            sb.Append($"{T("{=vi_ct_res_jury}Júri")}: {jurors.Count(v => v.Vote == CourtVote.Convict)} {T("{=vi_ct_res_for}a favor")}, " +
                      $"{jurors.Count(v => v.Vote == CourtVote.Acquit)} {T("{=vi_ct_res_against}contra")}, " +
                      $"{jurors.Count(v => v.Vote == CourtVote.Neutral)} {T("{=vi_ct_res_neu}neutros")}.\n\n");
            sb.Append(T("{=vi_ct_res_petition}A petição foi")).Append(' ').Append(granted ? T("{=vi_ct_res_granted}APROVADA") : T("{=vi_ct_res_refused}REJEITADA"));
            if (@case.Overruled) sb.Append(' ').Append(T("{=vi_ct_res_overruled}pelo governante, contra o júri"));
            sb.Append('.');
            if (granted)
            {
                sb.Append($"\n{@case.AmountApplied:N0} {T("{=vi_ct_res_collected}denares arrecadados de")} {@case.Recipients} {T("{=vi_ct_res_houses2}casas")}.");
                if (@case.PlayerContribution > 0) sb.Append($" {T("{=vi_ct_res_yours}Sua casa pagou")} {@case.PlayerContribution:N0}.");
                if (@case.PetitionerClanId == Clan.PlayerClan?.StringId && @case.Grant == PetitionGrant.Waiting)
                    sb.Append($"\n{T("{=vi_ct_res_spend}Você tem")} {Math.Max(0, Math.Ceiling(@case.GrantDeadline - GameAccess.Today))} {T("{=vi_ct_res_spend2}dias para gastar o ouro em obras na vila.")}");
            }
            var ruling = @case.Lines.LastOrDefault(l => l.Role == CourtRole.Ruler && l.Part == CourtPart.Ruler);
            if (!string.IsNullOrWhiteSpace(ruling?.Text)) sb.Append($"\n\n{CourtService.Name(ruling.HeroId)}: \"{ruling.Text}\"");
            return sb.ToString();
        }

        private static string PenaltyPt(CourtCase @case)
        {
            switch (@case.Penalty)
            {
                case CourtPenaltyKind.Fine:
                    var to = @case.Destination == CourtDestination.Houses ? $"{T("{=vi_ct_res_houses}dividida entre as casas do reino")} ({@case.Recipients})"
                        : @case.Destination == CourtDestination.Victim ? $"{T("{=vi_ct_res_victim}para")} {CourtService.VictimName(@case)} {T("{=vi_ct_res_comp}como indenização")}"
                        : $"{T("{=vi_ct_res_victim}para")} {CourtService.Name(@case.RulerId)}";
                    return $"{T("{=vi_ct_res_fine}Multa de")} {@case.AmountApplied:N0} {T("{=vi_ct_res_denars}denares")}, {to}.";
                case CourtPenaltyKind.Relation:
                    return $"{T("{=vi_ct_res_rel}Perde")} {@case.AmountApplied} {T("{=vi_ct_res_relwith}de relação com")} {CourtService.Name(@case.RulerId)}.";
                case CourtPenaltyKind.Renown:
                    return $"{T("{=vi_ct_res_ren}O clã perde")} {@case.AmountApplied} {T("{=vi_ct_res_renown}de renome")}.";
                case CourtPenaltyKind.Fief:
                    return $"{T("{=vi_ct_res_fief}Perde o feudo")} {CourtService.FiefName(@case)}. {T("{=vi_ct_res_fief2}O reino vai votar quem o recebe.")}";
                case CourtPenaltyKind.Expel:
                    return StatecraftConfig.Court.ExpelMode == CourtExpelMode.Direct
                        ? T("{=vi_ct_res_expelled}O clã foi expulso do reino.")
                        : T("{=vi_ct_res_expelvote}O reino vai votar a expulsão do clã.");
                default:
                    return T("{=vi_ct_res_none}Sem pena.");
            }
        }

        private static string CourtViewModelBase_Role(string role, bool petition) =>
            role == CourtRole.Ruler ? T("{=vi_ct_r_ruler}governante") : role == CourtRole.Accuser ? (petition ? T("{=vi_ct_r_petitioner}requerente") : T("{=vi_ct_r_accuser}acusador"))
            : role == CourtRole.Defendant ? T("{=vi_ct_r_defendant}réu") : T("{=vi_ct_r_juror}jurado");

        // ── Screen ──

        public static void Open(CourtCase @case)
        {
            if (@case == null) return;
            if (IsOpen) Close();
            try
            {
                _screen = ScreenManager.TopScreen;
                if (_screen == null) return;
                _dataSource = new CourtVM(@case, Close);
                _layer = new GauntletLayer("StatecraftCourt", LayerOrder, false);
                _movie = _layer.LoadMovie(MovieName, _dataSource);
                _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
                _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
                _layer.IsFocusLayer = true;
                _screen.AddLayer(_layer);
                ScreenManager.TrySetFocus(_layer);
                // Pause the campaign while the court is in session on screen.
                if (Campaign.Current != null && !Campaign.Current.TimeControlModeLock)
                {
                    Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
                    Campaign.Current.SetTimeControlModeLock(true);
                    _lockedTime = true;
                }
                if (@case.Status != CourtStatus.Pending) @case.Seen = true;
            }
            catch (Exception ex)
            {
                ModLog.Error("Court UI: could not open the court screen (prefab missing from Module/GUI/Prefabs?).", ex);
                Close();
                InformationManager.DisplayMessage(new InformationMessage("Statecraft: não foi possível abrir a corte (veja o Statecraft.log)."));
            }
        }

        public static void Close()
        {
            var layer = _layer;
            var dataSource = _dataSource;
            _layer = null;
            try
            {
                if (layer != null)
                {
                    if (_movie != null) layer.ReleaseMovie(_movie);
                    layer.InputRestrictions.ResetInputRestrictions();
                    ScreenManager.TryLoseFocus(layer);
                    _screen?.RemoveLayer(layer);
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("Court UI: failure while closing the screen.", ex);
            }
            if (_lockedTime && Campaign.Current != null) Campaign.Current.SetTimeControlModeLock(false);
            _lockedTime = false;
            try { dataSource?.OnFinalize(); } catch { /* finalization only */ }
            _movie = null;
            _dataSource = null;
            _screen = null;
            // Still the player's turn (closed with Esc): ask again later.
            var @case = dataSource?.Case;
            if (@case != null && @case.Status == CourtStatus.Pending && @case.Awaiting != null && !@case.PlayerAbstained && !Queue.Contains(@case.Id))
                Queue.Add(@case.Id);
            if (@case != null && @case.Status != CourtStatus.Pending) @case.Seen = true;
        }

        private static CourtCase PendingForPlayer() =>
            StatecraftStateBehavior.Current?.Courts.LastOrDefault(c => c.Status == CourtStatus.Pending && c.PlayerRole != null && !c.PlayerAbstained);

        /// <summary>From the kingdom screen: leave it, then open the latest case on the map (the court screen lives over the map).</summary>
        internal static void OpenLatestOnMap()
        {
            if (ScreenManager.TopScreen is SandBox.GauntletUI.GauntletKingdomScreen)
            {
                _openLatestOnMap = true;
                TaleWorlds.Core.Game.Current?.GameStateManager?.PopState();
            }
            else OpenLatest();
        }

        /// <summary>The pending case that involves the player, else the latest case of his kingdom (or involving him).</summary>
        public static string OpenLatest()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return "No campaign loaded.";
            var kingdom = Clan.PlayerClan?.Kingdom?.StringId;
            var @case = state.Courts.LastOrDefault(c => c.Status == CourtStatus.Pending && c.PlayerRole != null && !c.PlayerAbstained)
                        ?? state.Courts.LastOrDefault(c => c.Status != CourtStatus.Archived && (c.KingdomId == kingdom || c.PlayerRole != null));
            if (@case == null) return "No court case to show.";
            Queue.Remove(@case.Id);
            Open(@case);
            return $"Court #{@case.Id} opened.";
        }

        public static string OpenCase(int id)
        {
            var @case = StatecraftStateBehavior.Current?.Courts.FirstOrDefault(c => c.Id == id);
            if (@case == null) return "Case not found.";
            Open(@case);
            return $"Court #{@case.Id} opened.";
        }

        // ── Hotkey ──

        private static InputKey? Hotkey()
        {
            switch (C.ViewHotkey)
            {
                case "F9": return InputKey.F9;
                case "F10": return InputKey.F10;
                case "F11": return InputKey.F11;
                case "F12": return InputKey.F12;
                default: return null;
            }
        }

        private static bool HotkeyPressed()
        {
            if (!C.Enabled) return false;
            var key = Hotkey();
            if (key == null || !Input.IsKeyPressed(key.Value)) return false;
            if (C.ViewHotkeyCtrl && !(Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl))) return false;
            return ScreenManager.TopScreen is MapScreen;
        }

        /// <summary>"Ctrl+F9", or null if no key is set.</summary>
        public static string HotkeyText()
        {
            var key = Hotkey();
            return key == null ? null : (C.ViewHotkeyCtrl ? "Ctrl+" : "") + C.ViewHotkey;
        }

        private static string T(string idAndText) => new TextObject(idAndText).ToString();
    }
}
