namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 盤・手持ちの「押す」操作の数値 (Issue #342)。どれも **仮** で、決めるのはユーザー (PR #342 の相談)。
    /// ルール (置ける・マージできる) とは関係なく、指の扱いだけの数字なので Tools/line_sim.py には写さない。
    /// </summary>
    public static class LinePressDefs
    {
        /// <summary>長押しになるまでの秒。案は 0.3〜0.5 秒で、まん中の 0.4 を仮に置いた。</summary>
        public const float LongPressSeconds = 0.4f;

        /// <summary>
        /// 押している輪の表示を始める秒。ふつうのタップ (0.1 秒前後) では輪が一瞬ちらつかないよう、少し待ってから出す。
        /// 輪は、この秒から LongPressSeconds までで 0 → 1 に進む。
        /// </summary>
        public const float RingShowAfterSeconds = 0.12f;
    }

    /// <summary>押し始めから離すまでに起きたこと。</summary>
    public enum LinePressEvent
    {
        None,
        /// <summary>長押しになった。押している途中 (LongPressSeconds 後) か、離した瞬間にまだなら離したときに 1 回だけ出る。</summary>
        LongPress,
        /// <summary>タップ (短く押して、ずらさずに離した)。</summary>
        Tap,
        /// <summary>指をずらした・盤の外へ出た・ほかの指が触れた・Esc など。タップにも長押しにもならず、離しても何も起きない。</summary>
        Cancelled,
    }

    /// <summary>
    /// 1 回の押しっぱなしを、タップ・長押し・キャンセルのどれかに振り分ける。時間と指の位置は呼ぶ側 (Unity) が渡す
    /// (Core は UnityEngine を使わない。テストでは数字を直接渡す)。
    /// - 長押しのあとに指を離しても Tap にはならない (離した瞬間に「選んでいる設備をもう一度タップ = 解除」が効かないようにするため)。
    /// - slop より大きくずらしたらキャンセル (スクロール・ドラッグと長押しの区別)。長押しが決まったあとのずれは見ない。
    /// - longPressable = false (設備の無いマスなど) の押しは、長押しにならず、タップだけになる。
    /// </summary>
    public sealed class LinePressGesture
    {
        private enum Phase { Idle, Pressing, Fired, Cancelled }

        private Phase _phase;
        private float _x, _y, _start;
        private bool _longPressable;

        /// <summary>指をずらしてもよい幅 (画面の画素)。これより離れたらキャンセル。</summary>
        public float Slop { get; set; }

        public LinePressGesture(float slop = 24f)
        {
            Slop = slop;
        }

        /// <summary>押している最中 (長押しの決定を待っている・長押しが決まって離すのを待っている)。</summary>
        public bool Active => _phase == Phase.Pressing || _phase == Phase.Fired;

        /// <summary>長押しがもう決まった (離すまでタップにならない)。</summary>
        public bool Fired => _phase == Phase.Fired;

        /// <summary>押し始め。押している途中でもう一度呼ぶと最初からやり直す。</summary>
        public void Begin(float x, float y, float now, bool longPressable)
        {
            _phase = Phase.Pressing;
            _x = x;
            _y = y;
            _start = now;
            _longPressable = longPressable;
        }

        /// <summary>指が動いた。slop を超えたら Cancelled (1 回だけ)。長押しが決まったあとは見ない。</summary>
        public LinePressEvent Move(float x, float y, float now)
        {
            if (_phase != Phase.Pressing) return LinePressEvent.None;
            float dx = x - _x, dy = y - _y;
            if (dx * dx + dy * dy > Slop * Slop)
            {
                _phase = Phase.Cancelled;
                return LinePressEvent.Cancelled;
            }
            return Tick(now);
        }

        /// <summary>時間だけが進んだ (毎フレーム呼ぶ)。長押しの時間に届いたら LongPress (1 回だけ)。</summary>
        public LinePressEvent Tick(float now)
        {
            if (_phase != Phase.Pressing || !_longPressable) return LinePressEvent.None;
            if (now - _start < LinePressDefs.LongPressSeconds) return LinePressEvent.None;
            _phase = Phase.Fired;
            return LinePressEvent.LongPress;
        }

        /// <summary>指を離した。長押しの時間を過ぎていてまだ決まっていなければここで LongPress、短ければ Tap。決まったあと・キャンセルのあとは None。</summary>
        public LinePressEvent End(float x, float y, float now)
        {
            var phase = _phase;
            _phase = Phase.Idle;
            switch (phase)
            {
                case Phase.Pressing:
                    float dx = x - _x, dy = y - _y;
                    if (dx * dx + dy * dy > Slop * Slop) return LinePressEvent.Cancelled; // 離す直前にずれた分も見る
                    if (_longPressable && now - _start >= LinePressDefs.LongPressSeconds) return LinePressEvent.LongPress;
                    return LinePressEvent.Tap;
                default:
                    return LinePressEvent.None;
            }
        }

        /// <summary>外からやめさせる (盤の外へ出た・ほかの指・Esc・アプリが裏へ回った)。押していなければ何もしない。</summary>
        public LinePressEvent Cancel()
        {
            if (_phase != Phase.Pressing && _phase != Phase.Fired) return LinePressEvent.None;
            bool wasPressing = _phase == Phase.Pressing;
            _phase = Phase.Cancelled;
            // 長押しが決まったあとのキャンセルは、選んだものを取り消さない (選び直しの操作は別にある)
            return wasPressing ? LinePressEvent.Cancelled : LinePressEvent.None;
        }

        /// <summary>
        /// 長押しの輪の進み (0〜1)。0 = 出さない。タップでちらつかないよう RingShowAfterSeconds までは 0、
        /// そこから LongPressSeconds までで 0 → 1。長押しにならない押し (longPressable = false) や、押していないときは 0。
        /// </summary>
        public float Progress(float now)
        {
            if (_phase == Phase.Fired) return 1f;
            if (_phase != Phase.Pressing || !_longPressable) return 0f;
            float t = now - _start;
            if (t < LinePressDefs.RingShowAfterSeconds) return 0f;
            float p = (t - LinePressDefs.RingShowAfterSeconds) / (LinePressDefs.LongPressSeconds - LinePressDefs.RingShowAfterSeconds);
            return p < 0f ? 0f : p > 1f ? 1f : p;
        }
    }

    /// <summary>設備を選んでいるか (盤の設備か、手持ちのカードか)。Unity 側の PickKind と同じ並び。</summary>
    public enum LinePickKind { None, Hand, Piece }

    /// <summary>盤・手持ちへの押し方。</summary>
    public enum LinePressKind
    {
        Tap,
        LongPress,
        /// <summary>PC の右クリック。何も選んでいなければ長押しと同じに「選ぶ」。選んでいれば今までどおり「回す」。</summary>
        RightClick,
    }

    /// <summary>押したあとにすることの振り分け結果。</summary>
    public enum LineBoardPressAction
    {
        None,
        /// <summary>押した設備 (盤・手持ち) を選ぶ。</summary>
        Select,
        /// <summary>もう選んでいるものを長押しした: 選びはそのまま (ゴーストの位置・向きも動かさない)。</summary>
        KeepSelection,
        /// <summary>選びをやめる (選んでいる設備をもう一度タップ)。</summary>
        ClearSelection,
        /// <summary>選んでいる設備と押した設備のマージの確認を出す。</summary>
        StartMerge,
        /// <summary>置く場所の指定 (タップしたマスにゴーストを動かす。同じ場所をもう一度なら置く)。</summary>
        MoveGhost,
        /// <summary>選んでいる設備を 90 度回す (PC の右クリック)。</summary>
        Rotate,
        /// <summary>何も選ばず、使い方のひとことを出す (設備の無いマスをタップ)。</summary>
        Hint,
    }

    /// <summary>
    /// 盤・手持ちを「どう押したら何をするか」の表 (Issue #342)。Unity 側 (LineGame.BoardPick.cs) はこれを呼んで結果のとおりに動く。
    /// タップだけの操作 (#341) は今までどおり: 設備をタップで選ぶ → 置く先をタップ → もう一度同じ場所をタップで確定。
    /// 長押しが足すのは「押した設備を、ほかの操作に化けずに選ぶ」こと:
    /// 選んでいる最中でも、タップではマージが始まる・置く場所の指定になる所で、長押しはその設備を選ぶだけにする。
    /// 長押しのあとに指を離しても、Tap は出ない (LinePressGesture) ので、選んだ直後に解除されない。
    /// </summary>
    public static class LineBoardPress
    {
        /// <summary>
        /// 盤の上を押した。pick = いま選んでいるもの。onPiece = 押したマスに設備がある。onPickedPiece = それは選んでいる設備。
        /// canMerge = 選んでいる設備と押した設備がマージできる組 (盤の設備を選んでいるときだけ意味がある)。
        /// </summary>
        public static LineBoardPressAction OnBoard(LinePressKind press, LinePickKind pick, bool onPiece, bool onPickedPiece, bool canMerge)
        {
            switch (press)
            {
                case LinePressKind.RightClick:
                    if (pick != LinePickKind.None) return LineBoardPressAction.Rotate;
                    return onPiece ? LineBoardPressAction.Select : LineBoardPressAction.None;

                case LinePressKind.LongPress:
                    if (!onPiece) return LineBoardPressAction.None;
                    return onPickedPiece ? LineBoardPressAction.KeepSelection : LineBoardPressAction.Select;

                default: // Tap
                    if (pick == LinePickKind.None) return onPiece ? LineBoardPressAction.Select : LineBoardPressAction.Hint;
                    if (onPiece && pick == LinePickKind.Piece)
                    {
                        if (onPickedPiece) return LineBoardPressAction.ClearSelection;
                        return canMerge ? LineBoardPressAction.StartMerge : LineBoardPressAction.Select;
                    }
                    return LineBoardPressAction.MoveGhost;
            }
        }

        /// <summary>手持ちのカードを押した。isPicked = それがいま選んでいるカード。</summary>
        public static LineBoardPressAction OnHandCard(LinePressKind press, LinePickKind pick, bool isPicked)
        {
            switch (press)
            {
                case LinePressKind.RightClick:
                    if (pick != LinePickKind.None) return LineBoardPressAction.Rotate;
                    return LineBoardPressAction.Select;

                case LinePressKind.LongPress:
                    return isPicked ? LineBoardPressAction.KeepSelection : LineBoardPressAction.Select;

                default: // Tap
                    return isPicked ? LineBoardPressAction.ClearSelection : LineBoardPressAction.Select;
            }
        }
    }
}
