const base = import.meta.env.BASE_URL;

const character = (file, alt, className = "") => (
  <img className={className} src={`${base}${file}`} alt={alt} />
);

function Brand({ compact = false }) {
  return <div className={`brand ${compact ? "compact" : ""}`}><img src={`${base}vtool-icon.png`} /><span>vTool</span><b>3</b></div>;
}

function SetupWindow() {
  return (
    <section className="setup-window" aria-label="vToolの初回セットアップ画面">
      <div className="titlebar">
        <div className="titlebar-name"><img src={`${base}vtool-icon.png`} /> vTool</div>
        <div className="window-actions"><span>—</span><span>□</span><span>×</span></div>
      </div>
      <div className="setup-body">
        <div className="step"><span className="step-dot">1</span><span>画像</span><i></i><span className="step-dot muted">2</span><span className="muted-text">マイク</span></div>
        <h2>キャラクター画像を選びましょう</h2>
        <p>まずは画像を1枚選ぶだけで始められます</p>
        <div className="preview-card">
          <div className="preview-grid"></div>
          {character("character-mouth-open.png", "目あき・口あきのキャラクター")}
        </div>
        <button className="file-button">画像を選び直す</button>
        <button className="next-button">次へ <span>→</span></button>
      </div>
    </section>
  );
}

function Hero() {
  return <div className="content">
    <section className="copy-block">
      <Brand />
      <h1>画像1枚から、<br /><em>すぐ動く。</em></h1>
      <p className="lead">マイクに合わせて、あなたのキャラクターが<br className="desktop-only" />明るく、ぴょこっと動き出す。</p>
      <div className="features"><span><i>✓</i> かんたん設定</span><span><i>✓</i> OBS対応</span><span><i>✓</i> 無料</span></div>
      <div className="subcopy">口パク・まばたきも、あとから追加できます</div>
    </section>
    <div className="visual-block"><div className="window-shadow"></div><SetupWindow /></div>
  </div>;
}

const SlideHeader = ({ eyebrow, children, description }) => <header className="slide-header">
  <Brand compact />
  <div className="eyebrow">{eyebrow}</div>
  <h1>{children}</h1>
  <p>{description}</p>
</header>;

function StartSlide() {
  const steps = [
    { n: "1", title: "画像を選ぶ", note: "PNGを1枚選択", image: "character-eyes-open-mouth-closed.png" },
    { n: "2", title: "音を選ぶ", note: "使うマイクなどを選択", meter: true },
    { n: "3", title: "もう動く", note: "声に合わせて反応", image: "character-eyes-open-mouth-open.png", active: true },
  ];
  return <div className="slide-content"><SlideHeader eyebrow="かんたんスタート" description="難しい設定や、たくさんの画像は必要ありません。">たった2つ選べば、<em>準備完了。</em></SlideHeader>
    <div className="start-steps">{steps.map((s) => <article className={`start-card ${s.active ? "active" : ""}`} key={s.n}>
      <div className="number">{s.n}</div><h2>{s.title}</h2><p>{s.note}</p>
      <div className="step-visual">{s.image && character(s.image, s.title)}{s.meter && <div className="audio-panel"><strong>マイク</strong><div className="meter">{Array.from({length: 14},(_,i)=><i className={i<9?"on":""} key={i}></i>)}</div><span>声を検出しました</span></div>}</div>
    </article>)}</div>
    <div className="slide-note">あとから、口パクやまばたきも自由に追加できます</div>
  </div>;
}

const expressionItems = [
  ["character-eyes-open-mouth-closed.png", "目あき：口とじ"],
  ["character-eyes-open-mouth-open.png", "目あき：口あき"],
  ["character-eyes-closed-mouth-closed.png", "目とじ：口とじ"],
  ["character-eyes-closed-mouth-open.png", "目とじ：口あき"],
  ["character-mouth-small.png", "口あき（小）"],
  ["character-mouth-large.png", "口あき（大）"],
];

function ExpressionSlide() {
  return <div className="slide-content expression-slide"><SlideHeader eyebrow="表情・画像" description="必要な画像だけ登録すれば、足りない状態は近い画像で自動的に補います。">1枚から、<em>もっと豊かに。</em></SlideHeader>
    <div className="expression-grid">{expressionItems.map(([file,label], index)=><article key={file} className={index === 1 ? "featured" : ""}>
      <div className="expression-image">{character(file,label)}</div><strong>{label}</strong>{index === 1 && <span>話しているとき</span>}
    </article>)}</div>
    <div className="expression-footer"><span>自動まばたき</span><span>3段階の口パク</span><span>表情を自由に追加</span></div>
  </div>;
}

function AudioSlide() {
  const sources = [
    ["01", "マイク", "あなたの声に反応"], ["02", "PC全体の音", "通話や動画などに反応"], ["03", "アプリの音", "Discordなど1つに反応"]
  ];
  return <div className="slide-content audio-slide"><SlideHeader eyebrow="音声入力" description="用途に合わせて、キャラクターを動かす音を切り替えられます。">反応させる音を、<em>選べる。</em></SlideHeader>
    <div className="audio-layout"><div className="source-list">{sources.map(([n,title,note],i)=><article className={i===2?"selected":""} key={n}><span className="source-number">{n}</span><div><h2>{title}</h2><p>{note}</p></div>{i===2&&<b>選択中</b>}</article>)}</div>
      <div className="audio-preview"><div className="reaction-tag">アプリの音に反応中</div>{character("character-eyes-open-mouth-open.png","音に反応するキャラクター")}<div className="level-meter">{Array.from({length:22},(_,i)=><i className={i<15?"on":""} key={i}></i>)}</div><strong>Discord の音を検出しました</strong></div>
    </div>
    <div className="privacy-note">音声はPC内で処理され、録音や送信はされません</div>
  </div>;
}

function ObsSlide() {
  return <div className="slide-content obs-slide"><SlideHeader eyebrow="OBS対応" description="設定画面は別ウィンドウ。配信にはキャラクター画面だけを取り込めます。">配信画面だけ、<em>きれいに。</em></SlideHeader>
    <div className="obs-flow"><article className="capture-card"><div className="mini-title"><img src={`${base}vtool-icon.png`} /> vTool - キャラクター</div><div className="black-stage">{character("character-eyes-open-mouth-open.png","vToolのキャラクター画面")}</div><strong>vToolの画面</strong><p>背景は黒く見えても</p></article>
      <div className="flow-arrow"><span>OBSへ</span><b>→</b><small>透過を許可</small></div>
      <article className="capture-card result"><div className="stream-head">LIVE</div><div className="stream-stage"><div className="stream-copy"><b>JUST CHATTING</b><span>配信中</span></div>{character("character-eyes-open-mouth-open.png","OBSで透過されたキャラクター")}</div><strong>OBSの配信画面</strong><p>背景はきれいに透過</p></article></div>
    <div className="obs-tags"><span>ゲームキャプチャ</span><span>ウィンドウキャプチャ</span><span>設定画面は映り込みません</span></div>
  </div>;
}

function UsefulSlide() {
  const items = [
    ["Alt + 1", "表情をすぐ切り替え", "表情を追加するとホットキーを自動設定"],
    ["別画面", "設定は配信に映さない", "キャラクター画面をダブルクリックして開く"],
    ["手動更新", "配信中に勝手に更新しない", "お知らせを確認してからアップデート"],
    ["引き継ぎ", "v2の設定をそのまま", "画像や表情設定を初回起動時に移行"],
  ];
  return <div className="slide-content useful-slide"><SlideHeader eyebrow="配信のための使いやすさ" description="始めるときも、配信中も、迷いにくい操作を大切にしました。">シンプルだけど、<em>ちゃんと便利。</em></SlideHeader>
    <div className="useful-grid">{items.map(([tag,title,note])=><article key={tag}><span>{tag}</span><h2>{title}</h2><p>{note}</p></article>)}</div>
    <div className="closing"><img src={`${base}vtool-icon.png`} /><div><strong>vTool v3</strong><p>無料版も支援版も、すべて同じ機能です。</p></div><b>無料</b></div>
  </div>;
}

function AppFooter() { return <div className="footer-mark"><img src={`${base}vtool-icon.png`} /><span>声と画像で、すぐ配信。</span></div>; }

export function App() {
  const params = new URLSearchParams(window.location.search);
  const format = params.get("format") === "booth" ? "booth" : "x";
  const slide = Math.min(6, Math.max(1, Number(params.get("slide")) || 1));
  const slides = {1:<Hero />,2:<StartSlide />,3:<ExpressionSlide />,4:<AudioSlide />,5:<ObsSlide />,6:<UsefulSlide />};
  return <main className={`canvas ${format} slide-${slide}`}><div className="orb orb-one"></div><div className="orb orb-two"></div>{slides[slide]}<AppFooter /></main>;
}
