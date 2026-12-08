using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.ImageIdentifiers;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using Statecraft.Config;
using Statecraft.Court;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.UI
{
    /// <summary>Base with a compact setter: OnPropertyChangedWithValue tells Gauntlet which @Name changed.</summary>
    public abstract class CourtViewModelBase : ViewModel
    {
        protected void Set<TRef>(ref TRef field, TRef value, [CallerMemberName] string name = null) where TRef : class
        {
            if (EqualityComparer<TRef>.Default.Equals(field, value)) return;
            field = value;
            OnPropertyChangedWithValue(value, name);
        }

        protected void Set(ref bool field, bool value, [CallerMemberName] string name = null)
        {
            if (field == value) return;
            field = value;
            OnPropertyChangedWithValue(value, name);
        }

        protected static string T(string idAndText) => new TextObject(idAndText).ToString();

        internal static CharacterImageIdentifierVM Portrait(Hero hero) =>
            hero?.CharacterObject == null ? null : new CharacterImageIdentifierVM(CharacterCode.CreateFrom(hero.CharacterObject));

        /// <summary>Petitions reuse the votes: convict = support, acquit = reject.</summary>
        internal static string VoteLabel(string vote, bool petition = false) =>
            vote == CourtVote.Convict ? (petition ? T("{=vi_ct_support}Apoiar") : T("{=vi_ct_convict}Condenar"))
            : vote == CourtVote.Acquit ? (petition ? T("{=vi_ct_reject}Rejeitar") : T("{=vi_ct_acquit}Absolver"))
            : vote == CourtVote.Neutral ? T("{=vi_ct_neutral}Neutro") : "";

        internal static string RoleLabel(string role, bool petition = false) =>
            role == CourtRole.Ruler ? T("{=vi_ct_r_ruler}governante")
            : role == CourtRole.Accuser ? (petition ? T("{=vi_ct_r_petitioner}requerente") : T("{=vi_ct_r_accuser}acusador"))
            : role == CourtRole.Defendant ? T("{=vi_ct_r_defendant}réu") : T("{=vi_ct_r_juror}jurado");
    }

    /// <summary>One seat in the left column.</summary>
    public sealed class CourtSeatVM : CourtViewModelBase
    {
        public CourtSeatVM(Hero hero, string role, string vote, bool spoke, bool petition)
        {
            Portrait = Portrait(hero);
            NameText = hero?.Name?.ToString() ?? "?";
            ClanText = hero?.Clan?.Name?.ToString() ?? "";
            RoleText = RoleLabel(role, petition);
            VoteText = vote == null ? (spoke ? T("{=vi_ct_spoke}falou") : "...") : VoteLabel(vote, petition);
            IsConvict = vote == CourtVote.Convict;
            IsAcquit = vote == CourtVote.Acquit;
            IsPlayer = hero == Hero.MainHero;
        }

        [DataSourceProperty] public CharacterImageIdentifierVM Portrait { get; }
        [DataSourceProperty] public string NameText { get; }
        [DataSourceProperty] public string ClanText { get; }
        [DataSourceProperty] public string RoleText { get; }
        [DataSourceProperty] public string VoteText { get; }
        [DataSourceProperty] public bool IsConvict { get; }
        [DataSourceProperty] public bool IsAcquit { get; }
        [DataSourceProperty] public bool IsPlayer { get; }
    }

    /// <summary>One speech in the chat.</summary>
    public sealed class CourtLineVM : CourtViewModelBase
    {
        public CourtLineVM(CourtLine line, bool petition)
        {
            var hero = CourtService.FindHero(line.HeroId);
            Portrait = Portrait(hero);
            NameText = $"{hero?.Name?.ToString() ?? line.HeroId} ({RoleLabel(line.Role, petition)})";
            Text = line.Text;
            VoteText = line.Vote == null ? "" : VoteLabel(line.Vote, petition) + (line.Strength > 1 ? " " + new string('!', line.Strength - 1) : "");
            IsConvict = line.Vote == CourtVote.Convict;
            IsAcquit = line.Vote == CourtVote.Acquit;
            IsNeutral = line.Vote == CourtVote.Neutral;
        }

        [DataSourceProperty] public CharacterImageIdentifierVM Portrait { get; }
        [DataSourceProperty] public string NameText { get; }
        [DataSourceProperty] public string Text { get; }
        [DataSourceProperty] public string VoteText { get; }
        [DataSourceProperty] public bool IsConvict { get; }
        [DataSourceProperty] public bool IsAcquit { get; }
        [DataSourceProperty] public bool IsNeutral { get; }
    }

    /// <summary>
    /// Root ViewModel of the court screen (prefab StatecraftCourt.xml). Rebuilt from the CourtCase on every
    /// CourtService.Changed; the player's input (speech, vote, ruling) goes back through CourtService.Submit*.
    /// </summary>
    public sealed class CourtVM : CourtViewModelBase
    {
        /// <summary>Penalties the ruler may choose now (fief and expulsion only when the settings and the defendant allow).</summary>
        private string[] Penalties()
        {
            var list = new List<string> { CourtPenaltyKind.Fine, CourtPenaltyKind.Relation, CourtPenaltyKind.Renown };
            if (Fiefs().Count > 0) list.Add(CourtPenaltyKind.Fief);
            if (C.ExpelMode != CourtExpelMode.Off) list.Add(CourtPenaltyKind.Expel);
            list.Add(CourtPenaltyKind.None);
            return list.ToArray();
        }

        private List<TaleWorlds.CampaignSystem.Settlements.Settlement> Fiefs() => CourtService.TakeableFiefs(CourtService.FindHero(_case.DefendantId)?.Clan);
        private static readonly string[] Destinations = { CourtDestination.Houses, CourtDestination.Ruler, CourtDestination.Victim };

        private readonly CourtCase _case;
        private readonly Action _onClose;
        private string _titleText, _chargeText, _statusText, _resultText, _inputText = "", _inputTitle, _charCountText, _submitText, _errorText;
        private string _verdictText, _penaltyText, _amountText, _destinationText, _rulingHint;
        private bool _isInputVisible, _isVoteVisible, _isRulingVisible, _isAmountVisible, _isDestinationVisible, _canSubmit, _isDeliberating;
        private bool _isResolved, _canAbstain, _voteConvict, _voteAcquit, _voteNeutral, _isPenaltyVisible;
        private MBBindingList<CourtSeatVM> _seats = new MBBindingList<CourtSeatVM>();
        private MBBindingList<CourtLineVM> _lines = new MBBindingList<CourtLineVM>();

        // Ruling being built by the player.
        private string _verdict, _penalty = CourtPenaltyKind.Fine, _destination;
        private int _amount;
        private int _fiefIndex;

        public CourtVM(CourtCase @case, Action onClose)
        {
            _case = @case;
            _onClose = onClose;
            CourtService.Changed += OnCaseChanged;
            Refresh();
        }

        public CourtCase Case => _case;
        private bool Petition => CourtService.IsPetition(_case);

        public override void OnFinalize()
        {
            CourtService.Changed -= OnCaseChanged;
            base.OnFinalize();
        }

        private void OnCaseChanged(CourtCase @case)
        {
            if (@case == _case) Refresh();
        }

        // ── Labels ──
        [DataSourceProperty] public string CloseText => T("{=vi_ui_close}Fechar");
        [DataSourceProperty] public string AbstainText => T("{=vi_ct_abstain}Abster-me");
        [DataSourceProperty] public string ConvictText => VoteLabel(CourtVote.Convict, Petition);
        [DataSourceProperty] public string AcquitText => VoteLabel(CourtVote.Acquit, Petition);
        [DataSourceProperty] public string NeutralText => T("{=vi_ct_neutral}Neutro");
        [DataSourceProperty] public string SeatsHeader => T("{=vi_ct_seats}A corte");
        [DataSourceProperty] public int MaxChars => Math.Max(50, C.PlayerMaxChars);

        // ── Bound state ──
        [DataSourceProperty] public string TitleText { get => _titleText; set => Set(ref _titleText, value); }
        [DataSourceProperty] public string ChargeText { get => _chargeText; set => Set(ref _chargeText, value); }
        [DataSourceProperty] public string StatusText { get => _statusText; set => Set(ref _statusText, value); }
        [DataSourceProperty] public string ResultText { get => _resultText; set => Set(ref _resultText, value); }
        [DataSourceProperty] public string InputTitle { get => _inputTitle; set => Set(ref _inputTitle, value); }
        [DataSourceProperty] public string CharCountText { get => _charCountText; set => Set(ref _charCountText, value); }
        [DataSourceProperty] public string SubmitText { get => _submitText; set => Set(ref _submitText, value); }
        [DataSourceProperty] public string ErrorText { get => _errorText; set => Set(ref _errorText, value); }
        [DataSourceProperty] public bool IsInputVisible { get => _isInputVisible; set => Set(ref _isInputVisible, value); }
        [DataSourceProperty] public bool IsVoteVisible { get => _isVoteVisible; set => Set(ref _isVoteVisible, value); }
        [DataSourceProperty] public bool IsRulingVisible { get => _isRulingVisible; set => Set(ref _isRulingVisible, value); }
        [DataSourceProperty] public bool IsAmountVisible { get => _isAmountVisible; set => Set(ref _isAmountVisible, value); }
        [DataSourceProperty] public bool IsDestinationVisible { get => _isDestinationVisible; set => Set(ref _isDestinationVisible, value); }
        [DataSourceProperty] public bool IsPenaltyVisible { get => _isPenaltyVisible; set => Set(ref _isPenaltyVisible, value); }
        [DataSourceProperty] public bool CanSubmit { get => _canSubmit; set => Set(ref _canSubmit, value); }
        [DataSourceProperty] public bool IsDeliberating { get => _isDeliberating; set => Set(ref _isDeliberating, value); }
        [DataSourceProperty] public bool IsResolved { get => _isResolved; set => Set(ref _isResolved, value); }
        [DataSourceProperty] public bool CanAbstain { get => _canAbstain; set => Set(ref _canAbstain, value); }
        [DataSourceProperty] public bool VoteConvict { get => _voteConvict; set => Set(ref _voteConvict, value); }
        [DataSourceProperty] public bool VoteAcquit { get => _voteAcquit; set => Set(ref _voteAcquit, value); }
        [DataSourceProperty] public bool VoteNeutral { get => _voteNeutral; set => Set(ref _voteNeutral, value); }
        [DataSourceProperty] public string VerdictText { get => _verdictText; set => Set(ref _verdictText, value); }
        [DataSourceProperty] public string PenaltyText { get => _penaltyText; set => Set(ref _penaltyText, value); }
        [DataSourceProperty] public string AmountText { get => _amountText; set => Set(ref _amountText, value); }
        [DataSourceProperty] public string DestinationText { get => _destinationText; set => Set(ref _destinationText, value); }
        [DataSourceProperty] public string RulingHint { get => _rulingHint; set => Set(ref _rulingHint, value); }
        [DataSourceProperty] public MBBindingList<CourtSeatVM> Seats { get => _seats; set => Set(ref _seats, value); }
        [DataSourceProperty] public MBBindingList<CourtLineVM> Lines { get => _lines; set => Set(ref _lines, value); }

        /// <summary>Two-way: the text box writes here (RealText="@InputText").</summary>
        [DataSourceProperty]
        public string InputText
        {
            get => _inputText;
            set
            {
                value = value ?? "";
                if (value.Length > MaxChars) value = value.Substring(0, MaxChars);
                if (value == _inputText) return;
                _inputText = value;
                OnPropertyChangedWithValue(value);
                UpdateSubmit();
            }
        }

        // ── Refresh ──

        public void Refresh()
        {
            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == _case.KingdomId);
            TitleText = T("{=vi_ct_title}Corte de") + " " + (kingdom?.Name?.ToString() ?? "?");
            var petition = Petition;
            if (petition)
                ChargeText = $"{CourtService.Name(_case.AccuserId)} {T("{=vi_ct_asks}pede")} {_case.AmountAsked:N0} {T("{=vi_ct_res_denars}denares")} {T("{=vi_ct_for}para")} {CourtUi.TargetPt(_case)}" +
                             (_case.ProjectCost > 0 ? $" ({T("{=vi_ct_realcost}custo da obra")}: {_case.ProjectCost:N0})" : "") +
                             (string.IsNullOrEmpty(_case.Charge) ? "" : $": {_case.Charge}");
            else
                ChargeText = string.IsNullOrEmpty(_case.Charge)
                    ? $"{CourtService.Name(_case.AccuserId)} → {CourtService.Name(_case.DefendantId)}"
                    : $"{CourtService.Name(_case.AccuserId)} → {CourtService.Name(_case.DefendantId)}: {_case.Charge}";

            var lines = CourtService.Ordered(_case).ToList();
            var list = new MBBindingList<CourtLineVM>();
            foreach (var l in lines) list.Add(new CourtLineVM(l, petition));
            Lines = list;

            var seats = new MBBindingList<CourtSeatVM>();
            bool Spoke(string heroId) => lines.Any(l => l.HeroId == heroId);
            seats.Add(new CourtSeatVM(CourtService.FindHero(_case.RulerId), CourtRole.Ruler, null, Spoke(_case.RulerId), petition));
            seats.Add(new CourtSeatVM(CourtService.FindHero(_case.AccuserId), CourtRole.Accuser, null, Spoke(_case.AccuserId), petition));
            if (!petition) seats.Add(new CourtSeatVM(CourtService.FindHero(_case.DefendantId), CourtRole.Defendant, null, Spoke(_case.DefendantId), petition));
            foreach (var clanId in _case.Jury)
            {
                var leader = Clan.All.FirstOrDefault(c => c.StringId == clanId)?.Leader;
                var vote = lines.LastOrDefault(l => l.Role == CourtRole.Juror && l.HeroId == leader?.StringId)?.Vote;
                seats.Add(new CourtSeatVM(leader, CourtRole.Juror, vote, Spoke(leader?.StringId), petition));
            }
            Seats = seats;

            IsDeliberating = CourtService.IsDeliberating(_case);
            IsResolved = _case.Status != CourtStatus.Pending;
            var awaiting = _case.Status == CourtStatus.Pending ? _case.Awaiting : null;
            CanAbstain = awaiting != null;
            IsInputVisible = awaiting != null;
            IsVoteVisible = awaiting == CourtPart.PlayerJuror;
            IsRulingVisible = awaiting == CourtPart.Ruler;

            if (IsResolved) { StatusText = ""; ResultText = CourtUi.ResultText(_case); }
            else if (IsDeliberating) StatusText = T("{=vi_ct_deliberating}A corte delibera...");
            else if (awaiting != null) StatusText = T("{=vi_ct_yourturn}Sua vez.");
            else StatusText = T("{=vi_ct_waiting}Aguardando a corte...");

            switch (awaiting)
            {
                case CourtPart.Defense:
                    InputTitle = T("{=vi_ct_in_defense}Sua defesa:"); SubmitText = T("{=vi_ct_speak}Falar"); break;
                case CourtPart.PlayerJuror:
                    InputTitle = petition ? T("{=vi_ct_in_juror_p}Sua opinião sobre o pedido, e seu voto:") : T("{=vi_ct_in_juror}Sua opinião, e seu voto:");
                    SubmitText = T("{=vi_ct_speak}Falar"); break;
                case CourtPart.Ruler:
                    InputTitle = T("{=vi_ct_in_ruler}Seu pronunciamento:"); SubmitText = T("{=vi_ct_decide}Decidir");
                    if (_verdict == null) InitRuling();
                    UpdateRuling();
                    break;
            }
            UpdateSubmit();
        }

        private void UpdateSubmit()
        {
            CharCountText = $"{_inputText.Length}/{MaxChars}";
            var hasText = _inputText.Trim().Length >= 3;
            CanSubmit = IsInputVisible && !IsDeliberating && hasText &&
                        (!IsVoteVisible || VoteConvict || VoteAcquit || VoteNeutral);
        }

        // ── Vote (juror) ──
        public void ExecuteVoteConvict() { VoteConvict = true; VoteAcquit = false; VoteNeutral = false; UpdateSubmit(); }
        public void ExecuteVoteAcquit() { VoteConvict = false; VoteAcquit = true; VoteNeutral = false; UpdateSubmit(); }
        public void ExecuteVoteNeutral() { VoteConvict = false; VoteAcquit = false; VoteNeutral = true; UpdateSubmit(); }

        // ── Ruling (ruler) ──

        private void InitRuling()
        {
            _verdict = CourtService.JuryVerdict(_case);
            if (Petition) { _penalty = CourtPenaltyKind.None; _amount = MaxAmount(); return; }
            _destination = CourtService.FixedDestination() ?? CourtDestination.Houses;
            _amount = Math.Max(1, CourtService.MaxFine(CourtService.FindHero(_case.DefendantId)?.Clan) / 2);
        }

        private int MaxAmount()
        {
            if (Petition) return Math.Max(0, Math.Min(_case.AmountAsked, C.PetitionMax));
            switch (_penalty)
            {
                case CourtPenaltyKind.Fief:
                case CourtPenaltyKind.Expel: return 0;
                case CourtPenaltyKind.Fine: return CourtService.MaxFine(CourtService.FindHero(_case.DefendantId)?.Clan);
                case CourtPenaltyKind.Relation: return Math.Max(0, C.RelationPenaltyMax);
                case CourtPenaltyKind.Renown: return Math.Max(0, C.RenownPenaltyMax);
                default: return 0;
            }
        }

        private void UpdateRuling()
        {
            var jury = CourtService.JuryVerdict(_case);
            var (convict, acquit) = CourtService.Tally(_case);
            var cost = Math.Max(0, C.OverruleInfluenceCost);
            var ruler = CourtService.FindHero(_case.RulerId);
            var petition = Petition;
            VerdictText = T("{=vi_ct_verdict}Veredito:") + " " + VerdictLabel(_verdict, petition);
            var convicting = _verdict == CourtVote.Convict;
            IsPenaltyVisible = !petition;
            var heavy = _penalty == CourtPenaltyKind.Fief || _penalty == CourtPenaltyKind.Expel;
            IsAmountVisible = convicting && (petition || (_penalty != CourtPenaltyKind.None && !heavy));
            IsDestinationVisible = !petition && convicting && (_penalty == CourtPenaltyKind.Fine || _penalty == CourtPenaltyKind.Fief);
            PenaltyText = T("{=vi_ct_penalty}Pena:") + " " + (!convicting ? "-" :
                _penalty == CourtPenaltyKind.Fine ? T("{=vi_ct_p_fine}Multa") : _penalty == CourtPenaltyKind.Relation ? T("{=vi_ct_p_relation}Perda de relação com você")
                : _penalty == CourtPenaltyKind.Renown ? T("{=vi_ct_p_renown}Perda de renome")
                : _penalty == CourtPenaltyKind.Fief ? T("{=vi_ct_p_fief}Perda de feudo (votação do reino)")
                : _penalty == CourtPenaltyKind.Expel ? (C.ExpelMode == CourtExpelMode.Direct ? T("{=vi_ct_p_expel_direct}Expulsão do reino") : T("{=vi_ct_p_expel}Expulsão (votação do reino)"))
                : T("{=vi_ct_p_none}Nenhuma"));
            var max = MaxAmount();
            _amount = Math.Max(0, Math.Min(_amount, max));
            AmountText = petition ? $"{T("{=vi_ct_granted}Conceder")} {_amount:N0} / {max:N0}" : $"{_amount:N0} (máx. {max:N0})";
            var victim = CourtService.FindHero(_case.AccuserId)?.Clan?.Name?.ToString() ?? "?";
            var fiefs = Fiefs();
            if (_penalty == CourtPenaltyKind.Fief && fiefs.Count > 0)
                DestinationText = T("{=vi_ct_fief}Feudo:") + " " + fiefs[_fiefIndex % fiefs.Count].Name;
            else DestinationText = T("{=vi_ct_dest}Destino:") + " " + (_destination == CourtDestination.Ruler ? T("{=vi_ct_d_ruler}seu tesouro")
                : _destination == CourtDestination.Victim ? T("{=vi_ct_d_victim}indenização a") + " " + victim : T("{=vi_ct_d_houses}todas as casas"));
            var hint = $"{T("{=vi_ct_jury}Júri:")} {VerdictLabel(jury, petition)} ({convict} × {acquit}).";
            if (_verdict != jury)
                hint += " " + (ruler?.Clan != null && ruler.Clan.Influence >= cost
                    ? $"{T("{=vi_ct_overrule}Contrariar o júri custa")} {cost} {T("{=vi_ct_influence}de influência.")}"
                    : $"{T("{=vi_ct_nooverrule}Sem influência para contrariar o júri; vale o júri.")}");
            RulingHint = hint;
        }

        private static string VerdictLabel(string verdict, bool petition) =>
            verdict == CourtVote.Convict ? (petition ? T("{=vi_ct_v_granted}Aprovada") : T("{=vi_ct_v_convict}Condenado"))
            : (petition ? T("{=vi_ct_v_refused}Rejeitada") : T("{=vi_ct_v_acquit}Absolvido"));

        public void ExecuteToggleVerdict() { _verdict = _verdict == CourtVote.Convict ? CourtVote.Acquit : CourtVote.Convict; UpdateRuling(); }

        public void ExecuteNextPenalty()
        {
            var penalties = Penalties();
            _penalty = penalties[(Array.IndexOf(penalties, _penalty) + 1) % penalties.Length];
            _amount = Math.Max(1, MaxAmount() / 2);
            UpdateRuling();
        }

        public void ExecuteNextDestination()
        {
            if (_penalty == CourtPenaltyKind.Fief) { _fiefIndex++; UpdateRuling(); return; }
            // With a fixed law other than "houses", the destination cannot change.
            var law = CourtService.FixedDestination();
            if (law != null && law != CourtDestination.Houses) { _destination = law; UpdateRuling(); return; }
            var options = law == null || C.AllowCompensation ? Destinations : new[] { CourtDestination.Houses };
            if (law == CourtDestination.Houses) options = options.Where(d => d != CourtDestination.Ruler).ToArray();
            _destination = options[(Array.IndexOf(options, _destination) + 1) % options.Length];
            UpdateRuling();
        }

        public void ExecuteAmountUp() => Step(+1);
        public void ExecuteAmountDown() => Step(-1);

        private void Step(int sign)
        {
            var max = MaxAmount();
            var step = Petition || _penalty == CourtPenaltyKind.Fine ? Math.Max(100, max / 20) : 1;
            _amount = Math.Max(0, Math.Min(max, _amount + sign * step));
            UpdateRuling();
        }

        // ── Actions ──

        public void ExecuteSubmit()
        {
            if (!CanSubmit) return;
            string error;
            switch (_case.Awaiting)
            {
                case CourtPart.Defense: error = CourtService.SubmitDefense(_case, _inputText); break;
                case CourtPart.PlayerJuror:
                    error = CourtService.SubmitJuror(_case, _inputText, VoteConvict ? CourtVote.Convict : VoteAcquit ? CourtVote.Acquit : CourtVote.Neutral);
                    break;
                case CourtPart.Ruler:
                    error = CourtService.SubmitRuling(_case, new RulerDecision
                    {
                        Verdict = _verdict, Penalty = _verdict == CourtVote.Convict ? _penalty : CourtPenaltyKind.None, Amount = _amount,
                        FiefId = _penalty == CourtPenaltyKind.Fief && Fiefs().Count > 0 ? Fiefs()[_fiefIndex % Fiefs().Count].StringId : null,
                        Destination = _destination, CompensationReason = _destination == CourtDestination.Victim ? _inputText : null, Pronouncement = _inputText,
                    });
                    break;
                default: error = null; break;
            }
            ErrorText = error ?? "";
            if (error == null) { _inputText = ""; OnPropertyChanged(nameof(InputText)); VoteConvict = VoteAcquit = VoteNeutral = false; }
            Refresh();
        }

        public void ExecuteAbstain()
        {
            CourtService.Abstain(_case);
            Refresh();
        }

        public void ExecuteClose() => _onClose?.Invoke();
    }
}
