// HADAL Overseer panel (docs/22). Plain JS, no third-party code: the page runs under a strict CSP.
// The session token lives in sessionStorage and goes out as a Bearer header (no cookies, no CSRF).
"use strict";

const RESOURCES = ["Oxygen", "Energy", "Food", "Biomass", "Titanium", "Hadalite", "Alloy"];
const RESOURCE_TR = { Oxygen: "Oksijen", Energy: "Enerji", Food: "Gıda", Biomass: "Biyokütle", Titanium: "Titanyum", Hadalite: "Hadalit", Alloy: "Süperalaşım" };
const ROLE_TR = { owner: "Sahip", gm: "Oyun Yöneticisi", viewer: "İzleyici" };
const RANK = { viewer: 1, gm: 2, owner: 3 };

const state = { token: sessionStorage.getItem("overseer.token"), user: null };
const $ = (sel, root = document) => root.querySelector(sel);

// ---------------------------------------------------------------- DOM helpers (no innerHTML with data)
function el(tag, attrs = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (value === undefined || value === null || value === false) continue;
    if (key === "class") node.className = value;
    else if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
    else if (key === "value") node.value = value;
    else node.setAttribute(key, value === true ? "" : value);
  }
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return node;
}

/** replaceChildren that skips the null/false placeholders of conditional sections. */
const render = (root, ...children) => root.replaceChildren(...children.flat().filter((c) => c !== null && c !== undefined && c !== false));

function toast(text, bad = false) {
  const t = $("#toast");
  t.textContent = text;
  t.className = "toast show" + (bad ? " bad" : "");
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => (t.className = "toast"), 3200);
}

const fmtDate = (iso) => (iso ? new Date(iso).toLocaleString("tr-TR") : "—");
const fmtNum = (n) => Number(n || 0).toLocaleString("tr-TR");
const can = (role) => state.user && RANK[state.user.role] >= RANK[role];

// ---------------------------------------------------------------- API
async function api(path, options = {}) {
  const response = await fetch("api/" + path, {
    method: options.method || "GET",
    headers: Object.assign({ "Content-Type": "application/json" }, state.token ? { Authorization: "Bearer " + state.token } : {}),
    body: options.body ? JSON.stringify(options.body) : undefined,
  });
  if (response.status === 401 && path !== "login") {
    logout();
    throw new Error("Oturum sona erdi.");
  }
  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  if (!response.ok) throw new Error(explain(data && data.error) + (data && data.detail ? "\n" + data.detail : ""));
  return data;
}

const ERRORS = {
  InvalidCredentials: "Kullanıcı adı ya da şifre hatalı.",
  Forbidden: "Bu işlem için yetkin yok.",
  InvalidAmounts: "Geçerli bir miktar gir.",
  InvalidRewards: "En az bir pozitif ödül gir.",
  InvalidCode: "Kod 4–24 harf/rakam olmalı.",
  CodeExists: "Bu kod zaten var.",
  InvalidWindow: "Başlangıç, bitişten önce olmalı.",
  UnknownPlayer: "Oyuncu bulunamadı.",
  PlayerNotStarted: "Oyuncu henüz oyuna girmemiş.",
  InvalidCatalog: "Katalog geçersiz:",
  InvalidHours: "Süre (saat) gir.",
  InvalidAdmin: "Kullanıcı adı 3–32 karakter; rol sahip/gm/izleyici.",
  UsernameExists: "Bu kullanıcı adı alınmış.",
  CannotDisableSelf: "Kendi hesabını kapatamazsın.",
  InvalidVersion: "Sürüm 1.2.0 biçiminde olmalı.",
  InvalidUrl: "İndirme adresi https:// ile başlamalı.",
  ConfirmationRequired: "Silme onaylanmadı.",
  UnknownPack: "Mağaza paketi bulunamadı.",
  InvalidVip: "VIP seviyesi 0–15, puan 0–100.000.000 olmalı.",
};
const explain = (code) => ERRORS[code] || code || "İşlem başarısız.";

// ---------------------------------------------------------------- Session
async function login(event) {
  event.preventDefault();
  $("#login-error").textContent = "";
  try {
    const data = await api("login", {
      method: "POST",
      body: { username: $("#login-user").value.trim(), password: $("#login-pass").value },
    });
    state.token = data.token;
    sessionStorage.setItem("overseer.token", data.token);
    $("#login-pass").value = "";
    await start();
  } catch (error) {
    $("#login-error").textContent = error.message;
  }
}

function logout() {
  state.token = null;
  state.user = null;
  sessionStorage.removeItem("overseer.token");
  $("#app").classList.add("hidden");
  $("#login").classList.remove("hidden");
}

async function start() {
  if (!state.token) return logout();
  try {
    state.user = await api("me");
  } catch {
    return logout();
  }
  $("#who").textContent = `${state.user.username} · ${ROLE_TR[state.user.role] || state.user.role}`;
  document.querySelectorAll(".owner-only").forEach((n) => n.classList.toggle("hidden", !can("owner")));
  $("#login").classList.add("hidden");
  $("#app").classList.remove("hidden");
  route();
}

// ---------------------------------------------------------------- Router
const PAGES = { overview, players, kingdoms, coupons, events, mail, onboarding, economy, liveops, balance, chat, polls, audit, admins, logs };

function route() {
  if (!state.user) return;
  const [name, arg] = (location.hash.replace(/^#\//, "") || "overview").split("/");
  const page = PAGES[name] ? name : "overview";
  document.querySelectorAll(".sidebar a").forEach((a) => a.classList.toggle("active", a.dataset.page === page));
  const root = $("#page");
  render(root, el("p", { class: "muted" }, "Yükleniyor…"));
  PAGES[page](root, arg).catch((error) => {
    render(root, el("p", { class: "error" }, error.message));
  });
}

// ---------------------------------------------------------------- Pages
async function overview(root) {
  const s = await api("stats");
  const tile = (k, v, cls = "") => el("div", { class: "tile" }, el("div", { class: "k" }, k), el("div", { class: "v " + cls }, v));
  render(root, 
    el("h1", {}, "Özet"),
    el("div", { class: "tiles" },
      tile("Toplam oyuncu", fmtNum(s.players)),
      tile("Son 24 saat", fmtNum(s.playersLast24h)),
      tile("Şu an çevrimiçi", fmtNum(s.online), "ok"),
      tile("Kupon kullanımı", fmtNum(s.couponRedemptions)),
      tile("Katalog sürümü", "v" + s.catalogVersion),
      tile("Bakım modu", s.liveOps.maintenance ? "AÇIK" : "Kapalı", s.liveOps.maintenance ? "bad" : "ok")),
    s.liveOps.announcement ? el("p", { class: "muted" }, "Duyuru: " + s.liveOps.announcement) : null);
}

// A test leftover: no name, or made by a smoke/load run rather than the game client.
const looksTest = (p) => !p.displayName || p.clientVersion === "smoke" || p.clientVersion === "";

async function deleteAccounts(ids) {
  let done = 0;
  for (const id of ids) {
    await api(`players/${id}/delete`, { method: "POST", body: { confirm: "DELETE" } });
    done++;
  }
  return done;
}

async function players(root, selected) {
  const search = el("input", { placeholder: "Ad ya da hesap no ile ara", value: sessionStorage.getItem("overseer.q") || "" });
  const list = el("div");
  const orphans = el("div");
  const drawer = el("div", { class: "drawer" });
  const chosen = new Set();
  const owner = can("owner");
  let rows = [];

  const deleteChosen = el("button", { class: "danger", onclick: async () => {
    const names = rows.filter((p) => chosen.has(p.accountId)).map((p) => p.displayName || p.accountId.slice(0, 8));
    if (!names.length) return toast("Önce silinecek hesapları seç.", true);
    if (!confirm(`${names.length} hesap kalıcı olarak silinecek (üs, binalar, ittifak üyeliği, giriş bağlantıları):\n\n${names.join("\n")}\n\nEmin misin?`)) return;
    try {
      const n = await deleteAccounts([...chosen]);
      toast(`${n} hesap silindi.`);
      chosen.clear();
      await load();
    } catch (e) { toast(e.message, true); }
  } }, "Seçilenleri sil");

  const selectTests = el("button", { onclick: () => {
    rows.filter(looksTest).forEach((p) => chosen.add(p.accountId));
    draw();
  } }, "Test görünenleri seç");

  function draw() {
    deleteChosen.textContent = chosen.size ? `Seçilenleri sil (${chosen.size})` : "Seçilenleri sil";
    list.replaceChildren(el("table", {},
      el("thead", {}, el("tr", {}, [owner ? "" : null, "Oyuncu", "Hesap no", "Durum", "Kayıt", "Son giriş", "Koruma", "Sürüm"].filter((h) => h !== null).map((h) => el("th", {}, h)))),
      el("tbody", {}, rows.map((p) => el("tr", { class: "click", onclick: () => (location.hash = "#/players/" + p.accountId) },
        owner ? el("td", { onclick: (e) => e.stopPropagation() }, el("input", { type: "checkbox", checked: chosen.has(p.accountId) ? "" : null,
          onchange: (e) => { e.target.checked ? chosen.add(p.accountId) : chosen.delete(p.accountId); draw(); } })) : null,
        el("td", {}, p.displayName || el("span", { class: "muted" }, "(adsız)"), looksTest(p) ? el("span", { class: "pill off" }, " test?") : ""),
        el("td", { class: "mono" }, p.accountId.slice(0, 12)),
        el("td", {}, p.bannedUntil && new Date(p.bannedUntil) > new Date() ? el("span", { class: "pill off" }, "Banlı")
          : p.online ? el("span", { class: "pill on" }, "Çevrimiçi") : el("span", { class: "muted" }, "Çevrimdışı")),
        el("td", {}, fmtDate(p.createdAt)),
        el("td", {}, fmtDate(p.lastLoginAt)),
        el("td", {}, p.providers.length ? p.providers.join(", ") : el("span", { class: "warn" }, "korumasız")),
        el("td", { class: "mono" }, p.clientVersion || "—"))))));
  }

  async function load() {
    sessionStorage.setItem("overseer.q", search.value);
    rows = await api("players?q=" + encodeURIComponent(search.value.trim()));
    draw();
    await loadOrphans();
  }

  // Player rows with no account at all (left by acceptance and load tests); nobody can sign in to them.
  async function loadOrphans() {
    const items = await api("orphans");
    if (!items.length) return orphans.replaceChildren();
    orphans.replaceChildren(el("div", { class: "card" },
      el("h2", {}, `Hesabı olmayan oyuncu kayıtları (${items.length})`),
      el("p", { class: "muted" }, "Hiçbir hesaba bağlı değiller; kimse bunlarla giriş yapamaz. Test kalıntılarıdır."),
      el("table", {}, el("tbody", {}, items.map((o) => el("tr", {}, el("td", { class: "mono" }, o.identityKey), el("td", {}, fmtDate(o.createdAt)))))),
      owner ? el("button", { class: "danger", onclick: async () => {
        if (!confirm(`${items.length} sahipsiz oyuncu kaydı kalıcı olarak silinecek. Emin misin?`)) return;
        try {
          const r = await api("orphans/delete", { method: "POST", body: { identityKeys: items.map((o) => o.identityKey), confirm: "DELETE" } });
          toast(`${r.deleted} kayıt silindi.`);
          await loadOrphans();
        } catch (e) { toast(e.message, true); }
      } }, "Hepsini sil") : null));
  }

  search.addEventListener("keydown", (e) => e.key === "Enter" && load());
  render(root, el("h1", {}, "Oyuncular"),
    el("div", { class: "row" }, search, el("button", { onclick: load }, "Ara"), owner ? selectTests : null, owner ? deleteChosen : null),
    drawer, list, orphans);
  await load();
  if (selected) await playerDetail(drawer, selected);
}

async function playerDetail(root, id) {
  const d = await api("players/" + id);
  const p = d.player;
  const banned = p.bannedUntil && new Date(p.bannedUntil) > new Date();
  const amounts = Object.fromEntries(RESOURCES.map((r) => [r, el("input", { type: "number", step: "1", placeholder: "0" })]));
  const note = el("input", { placeholder: "Not (destek talebi, sebep…)" });
  const itemInputs = Object.fromEntries(GRANT_ITEMS.map(([id]) => [id, el("input", { type: "number", min: "0", step: "1", placeholder: "0" })]));
  const delivery = el("select", {},
    el("option", { value: "package" }, "Çantaya paket olarak"),
    el("option", { value: "direct" }, "Doğrudan cüzdana"));
  const banHours = el("input", { type: "number", min: "1", value: "24" });
  const packs = can("gm") ? await api("store/packs") : [];
  const pack = el("select", {}, packs.map((k) => el("option", { value: k.id },
    `${fmtNum(k.hadalite)}${k.bonus ? " + " + fmtNum(k.bonus) : ""} Hadalit · $${(k.priceCents / 100).toFixed(2)} · ${fmtNum(k.vipPoints)} VIP puanı`)));
  const packNote = el("input", { placeholder: "Not (ör. test satın alması, destek)" });
  const vipLevel = el("select", {}, el("option", { value: "" }, "— puanla ayarla —"),
    Array.from({ length: 16 }, (_, i) => el("option", { value: i }, `VIP ${i}`)));
  const vipPoints = el("input", { type: "number", min: "0", value: d.vip ? d.vip.points : 0 });

  // Heroes and troop packs (GiftItems): chosen here, they land in the bag and the player uses them.
  const meta = can("gm") ? await api("events/meta") : null;
  const gifts = [];
  const giftList = el("div", { class: "rewards" });
  const drawGifts = () => render(giftList, gifts.length === 0 ? el("span", { class: "muted" }, "Henüz eklenmedi.") :
    gifts.map((g, i) => el("div", { class: "reward" }, el("span", {}, `${bagName(g.id)} × ${g.count}`),
      el("button", { class: "ghost", onclick: () => { gifts.splice(i, 1); drawGifts(); } }, "×"))));
  let heroForm = null, troopForm = null;
  if (meta) {
    const hero = el("select", {}, meta.heroes.map((h) => el("option", { value: h.id }, `${HERO_TR[h.id] || h.id} (${RARITY_NAME[h.rarity] || h.rarity})`)));
    const stars = el("select", {}, Array.from({ length: meta.heroRules.maxStars }, (_, i) => el("option", { value: i + 1 }, `${i + 1} yıldız`)));
    const level = el("input", { type: "number", min: "1", value: "1" });
    const heroCount = el("input", { type: "number", min: "1", value: "1" });
    const power = el("b", {}, "");
    const syncHero = () => {
      const cap = Number(stars.value) * meta.heroRules.levelCapPerStar;
      level.max = cap;
      if (Number(level.value) > cap) level.value = cap;
      if (Number(level.value) < 1) level.value = 1;
      const h = meta.heroes.find((x) => x.id === hero.value);
      power.textContent = `Güç ${fmtNum(heroPower(h.basePower, Number(level.value), Number(stars.value)))} · en yüksek seviye ${cap}`;
    };
    [hero, stars, level].forEach((n) => n.addEventListener("input", syncHero));
    [hero, stars].forEach((n) => n.addEventListener("change", syncHero));
    syncHero();
    heroForm = el("div", { class: "row" },
      el("label", {}, "Kahraman", hero), el("label", {}, "Yıldız", stars), el("label", {}, "Seviye", level), el("label", {}, "Adet", heroCount),
      el("span", { class: "muted" }, power),
      el("button", { onclick: () => { syncHero(); gifts.push({ id: `herogift_${hero.value}_${level.value}_${stars.value}`, count: Math.max(1, Number(heroCount.value)) }); drawGifts(); } }, "+ Listeye ekle"));

    const type = el("select", {}, meta.troops.types.map((t) => el("option", { value: t }, TROOP_TR[t] || t)));
    const tier = el("select", {}, Array.from({ length: meta.troops.tiers }, (_, i) => el("option", { value: i + 1 }, `T${i + 1}`)));
    const perPack = el("input", { type: "number", min: "1", value: "500" });
    const packs = el("input", { type: "number", min: "1", value: "1" });
    troopForm = el("div", { class: "row" },
      el("label", {}, "Asker türü", type), el("label", {}, "Kademe", tier), el("label", {}, "Paket başına asker", perPack), el("label", {}, "Paket sayısı", packs),
      el("button", { onclick: () => { gifts.push({ id: `troops_${type.value}_${tier.value}_${Math.max(1, Number(perPack.value))}`, count: Math.max(1, Number(packs.value)) }); drawGifts(); } }, "+ Listeye ekle"));
    drawGifts();
  }
  const banReason = el("input", { placeholder: "Sebep" });

  async function grant() {
    const body = { amounts: {}, note: note.value, packages: delivery.value === "package", items: {} };
    for (const r of RESOURCES) if (amounts[r].value) body.amounts[r] = Number(amounts[r].value);
    for (const [id, input] of Object.entries(itemInputs)) if (Number(input.value) > 0) body.items[id] = Number(input.value);
    for (const g of gifts) body.items[g.id] = (body.items[g.id] || 0) + g.count;
    await api(`players/${id}/grant`, { method: "POST", body });
    toast(body.packages ? "Paketler oyuncunun çantasına gönderildi." : "Kaynaklar cüzdana eklendi.");
    route();
  }

  const actions = can("gm") ? [
    el("h2", {}, "Kaynak ver / al (eksi değer düşer)"),
    el("p", { class: "muted" }, "Paket: her kaynak tam miktarında bir paket olarak çantaya düşer, oyuncu dilediğinde açar (depo sınırını aşabilir). " +
      "Doğrudan: hemen cüzdana eklenir, depo sınırını aşabilir. Hadalit ve Süperalaşım her zaman doğrudan eklenir."),
    el("div", { class: "row" }, RESOURCES.map((r) => el("label", {}, RESOURCE_TR[r], amounts[r])), el("label", {}, "Teslim", delivery), note),
    heroForm ? [
      el("h2", {}, "Kahraman gönder (çantaya)"),
      el("p", { class: "muted" }, "Oyuncu çantasından kullanınca kahraman bu seviye ve yıldızla katılır. Kahramana zaten sahipse, seviyesi ve yıldızı en az bu değere yükselir; asla düşmez."),
      heroForm,
      el("h2", {}, "Asker gönder (çantaya)"),
      el("p", { class: "muted" }, "Oyuncu paketi kullanınca askerler üssündeki orduya katılır (kışla sınırını aşabilir)."),
      troopForm,
      el("h2", {}, "Gönderilecek kahraman ve askerler"),
      giftList] : null,
    el("h2", {}, "Eşya gönder (çantaya)"),
    el("div", { class: "row" }, GRANT_ITEMS.map(([id, name]) => el("label", {}, name, itemInputs[id])),
      el("button", { class: "primary", onclick: () => grant().catch((e) => toast(e.message, true)) }, "Uygula")),
    el("h2", {}, "Posta gönder"),
    el("p", { class: "muted" }, "Oyuncunun oyun içi posta kutusuna düşer; ekler oyuncu \"Al\" deyince çantaya ve cüzdana geçer. Posta 30 gün sonra silinir, alınmamış ekler de gider."),
    mailForm((body) => api(`players/${id}/mail`, { method: "POST", body }).then(() => toast("Posta gönderildi."))),
    el("h2", {}, "VIP ayarla"),
    el("p", { class: "muted" }, "Bir seviye seçersen puan o seviyenin eşiğine ayarlanır; seçmezsen yazdığın puan aynen uygulanır (artırma ya da azaltma)."),
    el("div", { class: "row" }, el("label", {}, "VIP seviyesi", vipLevel), el("label", {}, "VIP puanı", vipPoints),
      el("button", { class: "primary", onclick: () => api(`players/${id}/vip`, { method: "POST",
        body: vipLevel.value !== "" ? { level: Number(vipLevel.value), note: "" } : { points: Number(vipPoints.value), note: "" } })
        .then((r) => { toast(`VIP ${r.level} · ${fmtNum(r.points)} puan`); route(); }, (e) => toast(e.message, true)) }, "VIP'i uygula")),
    el("h2", {}, "Mağaza paketi ver (satın alma gibi)"),
    el("p", { class: "muted" }, "Paketin Hadalit'i doğrudan cüzdana, aynı miktarda VIP puanı da hesaba eklenir. Ödeme sistemi gelene kadar test ve destek için."),
    el("div", { class: "row" }, el("label", {}, "Paket", pack), el("label", {}, "Not", packNote),
      el("button", { class: "primary", onclick: () => confirm("Paket oyuncuya verilsin mi?") && api(`players/${id}/purchase`, { method: "POST", body: { packId: pack.value, note: packNote.value } })
        .then(() => { toast("Paket verildi."); route(); }, (e) => toast(e.message, true)) }, "Paketi ver")),
    el("h2", {}, "Yaptırım"),
    el("div", { class: "row" },
      banned
        ? el("button", { onclick: () => api(`players/${id}/unban`, { method: "POST" }).then(() => { toast("Ban kaldırıldı."); route(); }, (e) => toast(e.message, true)) }, "Banı kaldır")
        : [el("label", {}, "Süre (saat)", banHours), el("label", {}, "Sebep", banReason),
           el("button", { class: "danger", onclick: () => api(`players/${id}/ban`, { method: "POST", body: { hours: Number(banHours.value), reason: banReason.value } })
             .then(() => { toast("Oyuncu banlandı."); route(); }, (e) => toast(e.message, true)) }, "Banla")],
      el("button", { onclick: () => api(`players/${id}/kick`, { method: "POST" }).then((r) => toast(r.kicked ? "Oturum kapatıldı." : "Oyuncu çevrimdışı."), (e) => toast(e.message, true)) }, "Oturumu kapat"),
      el("button", { onclick: () => (location.hash = "#/coupons/" + id) }, "Bu oyuncuya kupon")),
    can("owner") ? [
      el("h2", {}, "Hesabı sil"),
      el("p", { class: "muted" }, "Test hesapları için: hesap, üs, binalar, ittifak üyeliği ve giriş bağlantıları kalıcı olarak silinir. Geri alınamaz."),
      el("button", { class: "danger", onclick: async () => {
        if (!confirm(`"${p.displayName || id}" hesabı kalıcı olarak silinecek. Emin misin?`)) return;
        try {
          await deleteAccounts([id]);
          toast("Hesap silindi.");
          location.hash = "#/players";
        } catch (e) { toast(e.message, true); }
      } }, "Hesabı kalıcı olarak sil")] : null,
  ] : [];

  render(root, el("div", { class: "card" },
    el("h1", {}, p.displayName, " ", el("span", { class: "muted mono" }, p.accountId)),
    el("p", { class: "muted" },
      `Kayıt ${fmtDate(p.createdAt)} · Son giriş ${fmtDate(p.lastLoginAt)} · ${p.online ? "Çevrimiçi" : "Çevrimdışı"}`,
      d.vip ? el("span", { class: "pill on" }, ` VIP ${d.vip.level} · ${fmtNum(d.vip.points)} puan `) : "",
      d.kingdom ? el("span", { class: "pill" }, ` Krallık #${d.kingdom} `) : "",
      banned ? el("span", { class: "bad" }, ` · Banlı: ${fmtDate(p.bannedUntil)} (${p.banReason})`) : ""),
    el("div", { class: "grid2" },
      el("div", {},
        el("h2", {}, "Kaynaklar"),
        el("table", {}, el("tbody", {},
          RESOURCES.map((r) => el("tr", {}, el("td", {}, RESOURCE_TR[r]), el("td", { class: "mono" }, fmtNum(d.wallet[r])))))),
        el("h2", {}, "Çanta"),
        el("table", {}, el("tbody", {},
          Object.keys(d.bag || {}).length === 0
            ? el("tr", {}, el("td", { class: "muted" }, "Çanta boş."))
            : Object.entries(d.bag).map(([id, n]) => el("tr", {}, el("td", {}, bagName(id)), el("td", { class: "mono" }, "× " + fmtNum(n))))))),
      el("div", {},
        el("h2", {}, "Binalar"),
        el("table", {}, el("tbody", {},
          d.buildings.map((b) => el("tr", {}, el("td", {}, b.definitionId), el("td", {}, `Halka ${b.ring} · Yuva ${b.sector}`),
            el("td", {}, `Sv. ${b.level}`, b.constructionEndsAt ? el("span", { class: "warn" }, " · inşaatta") : ""))))))),
    actions));
}

/** Items the panel can send: speed-ups and chests. */
const GRANT_ITEMS = [
  ["speed_any_5", "Evrensel hızlandırma 5 dk"], ["speed_any_60", "Evrensel hızlandırma 1 sa"], ["speed_any_480", "Evrensel hızlandırma 8 sa"],
  ["speed_build_60", "İnşa hızlandırma 1 sa"], ["speed_train_60", "Eğitim hızlandırma 1 sa"], ["speed_heal_60", "İyileştirme hızlandırma 1 sa"],
  ["speed_research_60", "Araştırma hızlandırma 1 sa"], ["speed_march_p25", "Yürüyüş hızlandırma %25"], ["speed_march_p50", "Yürüyüş hızlandırma %50"],
  ["chest_bronze", "Bronz sandık"], ["chest_silver", "Gümüş sandık"], ["chest_gold", "Altın sandık"],
  ["vip_100", "VIP puanı 100"], ["vip_500", "VIP puanı 500"], ["vip_1000", "VIP puanı 1.000"], ["vip_5000", "VIP puanı 5.000"],
  ["teleport_random", "Rastgele teleport"], ["teleport_target", "Hedefli teleport"], ["teleport_alliance", "İttifak teleportu"], ["rename_card", "İsim değiştirme kartı"],
];

const HERO_TR = { mara: "Komutan Elias Rourke", lyra: "Dr. Lyra Moss", tess: "Tess Ruiz", kael: "Kael", orin: "Dr. Orin Hale", juno: "Juno Vega", sable: "Sable", aelis: "Aelis" };
const TROOP_TR = { armored: "Zırhlı Dalgıç", harpoon: "Zıpkıncı", arc: "Ark Askeri", driller: "Delici" };
const RARITY_NAME = { common: "Sıradan", rare: "Nadir", epic: "Destansı", legendary: "Efsanevi" };

/** Hero power as the game computes it (HeroRules.Power): rarity base × level × stars. */
const heroPower = (basePower, level, stars) => Math.round(basePower * (1 + Math.max(0, level - 1) * 0.1) * (1 + Math.max(0, stars - 1) * 0.2));

/** "cap_Titanium_250000" → "Titanyum paketi 250.000"; gifts by their hero or troops; other items keep their id. */
function bagName(id) {
  const m = /^cap_([A-Za-z]+)_(\d+)$/.exec(id);
  if (m) return `${RESOURCE_TR[m[1]] || m[1]} paketi ${fmtNum(Number(m[2]))}`;
  const h = /^herogift_([a-z0-9]+)_(\d+)_(\d+)$/.exec(id);
  if (h) return `Kahraman: ${HERO_TR[h[1]] || h[1]} · Sv. ${h[2]} · ${h[3]}★`;
  const v = /^vip_(\d+)$/.exec(id);
  if (v) return `VIP puanı ${fmtNum(Number(v[1]))}`;
  const t = /^troops_([a-z0-9]+)_(\d+)_(\d+)$/.exec(id);
  if (t) return `Asker paketi: ${fmtNum(Number(t[3]))} × T${t[2]} ${TROOP_TR[t[1]] || t[1]}`;
  const known = GRANT_ITEMS.find(([itemId]) => itemId === id);
  return known ? known[1] : id;
}

/**
 * The mail form (docs/29 §2.1): sender, title, text and attachments in the grant's shape (resources, bag items).
 * `send` gets the request body and returns a promise; the form clears once it resolves (unless with false).
 */
function mailForm(send) {
  const sender = el("input", { placeholder: "Boş: HADAL Komuta", maxlength: "40" });
  const title = el("input", { placeholder: "Başlık", maxlength: "80" });
  const text = el("textarea", { class: "short mail-body", placeholder: "Mesaj", maxlength: "2000" });
  const note = el("input", { placeholder: "Not (denetim kaydı için)" });
  const amounts = Object.fromEntries(RESOURCES.map((r) => [r, el("input", { type: "number", min: "0", step: "1", placeholder: "0" })]));
  const items = Object.fromEntries(GRANT_ITEMS.map(([id]) => [id, el("input", { type: "number", min: "0", step: "1", placeholder: "0" })]));
  const button = el("button", { class: "primary" }, "Posta gönder");
  button.addEventListener("click", async () => {
    const body = { title: title.value.trim(), body: text.value.trim(), sender: sender.value.trim(), amounts: {}, items: {}, note: note.value };
    if (!body.title) return toast("Başlık gerekli.", true);
    for (const r of RESOURCES) if (Number(amounts[r].value) > 0) body.amounts[r] = Number(amounts[r].value);
    for (const [id, input] of Object.entries(items)) if (Number(input.value) > 0) body.items[id] = Number(input.value);
    button.disabled = true;
    try {
      if ((await send(body)) === false) return; // cancelled: keep what was typed
      [sender, title, text, note, ...Object.values(amounts), ...Object.values(items)].forEach((n) => (n.value = ""));
    } catch (e) {
      toast(e.message, true);
    } finally {
      button.disabled = false;
    }
  });
  return el("div", { class: "mail-form" },
    el("div", { class: "row" }, el("label", {}, "Gönderen", sender), el("label", {}, "Başlık", title)),
    el("label", {}, "Mesaj", text),
    el("p", { class: "muted" }, "Ek: kaynaklar (oyuncu alınca kapsül olarak çantaya; Hadalit ve Süperalaşım cüzdana)"),
    el("div", { class: "row" }, RESOURCES.map((r) => el("label", {}, RESOURCE_TR[r], amounts[r]))),
    el("p", { class: "muted" }, "Ek: eşyalar (çantaya)"),
    el("div", { class: "row" }, GRANT_ITEMS.map(([id, name]) => el("label", {}, name, items[id]))),
    el("div", { class: "row" }, el("label", {}, "Not", note), button));
}

/** Mail to every player (an announcement, a compensation after maintenance). */
async function mail(root) {
  if (!can("gm")) return render(root, el("div", { class: "card" }, el("h1", {}, "Posta"), el("p", { class: "muted" }, "Posta göndermek için Oyun Yöneticisi yetkisi gerekir.")));
  render(root, el("div", { class: "card" },
    el("h1", {}, "Herkese posta gönder"),
    el("p", { class: "muted" }, "Şu an kayıtlı her oyuncunun posta kutusuna birer kopya düşer (sonra katılanlara gitmez). " +
      "Ekleri her oyuncu kendisi alır; posta 30 gün sonra silinir. Tek bir oyuncuya göndermek için oyuncunun sayfasını kullan."),
    mailForm(async (body) => {
      if (!confirm(`"${body.title}" başlıklı posta TÜM oyunculara gönderilsin mi?`)) return false;
      const r = await api("mail/all", { method: "POST", body });
      toast(`Posta ${fmtNum(r.sent)} oyuncuya gönderildi.`);
    })));
}

async function coupons(root, targetId) {
  const rows = await api("coupons");
  const code = el("input", { placeholder: "Boş bırak: otomatik" });
  const rewards = Object.fromEntries(RESOURCES.map((r) => [r, el("input", { type: "number", min: "0", placeholder: "0" })]));
  const kind = el("select", {}, el("option", { value: "all" }, "Herkes"), el("option", { value: "one" }, "Tek oyuncu"));
  const target = el("input", { placeholder: "Oyuncunun hesap numarası", value: targetId || "" });
  const max = el("input", { type: "number", min: "0", value: "0" });
  const starts = el("input", { type: "datetime-local" });
  const ends = el("input", { type: "datetime-local" });
  const note = el("input", { placeholder: "Not (kampanya adı…)" });
  const targetRow = el("label", {}, "Oyuncu (hesap no)", target);
  if (targetId) kind.value = "one";
  const syncKind = () => targetRow.classList.toggle("hidden", kind.value !== "one");
  kind.addEventListener("change", syncKind);
  syncKind();

  async function create() {
    if (kind.value === "one" && !target.value.trim()) throw new Error("Tek oyunculuk kupon için hesap numarası gir.");
    const body = {
      code: code.value.trim(), rewards: {}, maxRedemptions: Number(max.value || 0), note: note.value,
      startsAt: starts.value ? new Date(starts.value).toISOString() : null,
      expiresAt: ends.value ? new Date(ends.value).toISOString() : null,
      targetAccountId: kind.value === "one" ? target.value.trim() : null,
    };
    for (const r of RESOURCES) if (Number(rewards[r].value) > 0) body.rewards[r] = Number(rewards[r].value);
    const created = await api("coupons", { method: "POST", body });
    toast("Kupon oluşturuldu: " + created.code);
    location.hash = "#/coupons";
    route();
  }

  const status = (c) => {
    const now = new Date();
    if (!c.active) return el("span", { class: "pill off" }, "Kapalı");
    if (c.startsAt && new Date(c.startsAt) > now) return el("span", { class: "pill" }, "Başlamadı");
    if (c.expiresAt && new Date(c.expiresAt) <= now) return el("span", { class: "pill off" }, "Süresi doldu");
    if (c.maxRedemptions > 0 && c.redeemed >= c.maxRedemptions) return el("span", { class: "pill off" }, "Limit doldu");
    return el("span", { class: "pill on" }, "Aktif");
  };

  render(root, 
    el("h1", {}, "Hediye Kuponları"),
    can("gm") ? el("div", { class: "card" },
      el("div", { class: "row" }, el("label", {}, "Kod", code), el("label", {}, "Kimin için", kind), targetRow,
        el("label", {}, "Toplam limit (0 = sınırsız)", max)),
      el("div", { class: "row" }, RESOURCES.map((r) => el("label", {}, RESOURCE_TR[r], rewards[r]))),
      el("div", { class: "row" }, el("label", {}, "Başlangıç (boş = hemen)", starts), el("label", {}, "Bitiş (boş = süresiz)", ends), el("label", {}, "Not", note),
        el("button", { class: "primary", onclick: () => create().catch((e) => toast(e.message, true)) }, "Kupon oluştur")),
      el("p", { class: "muted" }, "Her oyuncu bir kodu en fazla bir kez kullanabilir. Tek oyuncuya özel kodu başkası kullanamaz.")) : null,
    el("h2", {}, "Kuponlar"),
    el("table", {},
      el("thead", {}, el("tr", {}, ["Kod", "Ödül", "Kimin için", "Kullanım", "Geçerlilik", "Durum", "Not", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, rows.map((c) => el("tr", {},
        el("td", { class: "mono" }, c.code),
        el("td", {}, Object.entries(c.rewards).map(([r, v]) => `${fmtNum(v)} ${RESOURCE_TR[r] || r}`).join(", ")),
        el("td", { class: "mono" }, c.targetAccountId ? c.targetAccountId.slice(0, 12) : "Herkes"),
        el("td", {}, `${fmtNum(c.redeemed)} / ${c.maxRedemptions > 0 ? fmtNum(c.maxRedemptions) : "∞"}`),
        el("td", {}, `${c.startsAt ? fmtDate(c.startsAt) : "hemen"} → ${c.expiresAt ? fmtDate(c.expiresAt) : "süresiz"}`),
        el("td", {}, status(c)),
        el("td", { class: "muted" }, c.note),
        el("td", {}, can("gm") ? el("button", {
          onclick: () => api(`coupons/${c.code}/active`, { method: "POST", body: { active: !c.active } }).then(() => route(), (e) => toast(e.message, true)),
        }, c.active ? "Kapat" : "Aç") : ""))))));
}

// Kingdoms (docs/39): every kingdom with members and active players; open the next, status, cap, age window.
async function kingdoms(root) {
  const rows = await api("kingdoms");
  const STATUS_TR = { open: "Açık", full: "Dolu", closed: "Kapalı" };
  const owner = can("owner");
  const save = (k, body) => api(`kingdoms/${k.id}`, { method: "POST", body }).then(() => { toast(`Krallık #${k.number} güncellendi.`); route(); }, (e) => toast(e.message, true));
  render(root,
    el("h1", {}, "Krallıklar"),
    el("p", { class: "muted" }, "Her krallık ayrı bir dünya: haritası, dünya sohbeti, ittifakları ve sıralamaları kendine. Yeni hesaplar en yeni açık krallığa girer; " +
      "üye sınırına ya da açık kalma süresine ulaşınca krallık dolar ve sıradaki kendiliğinden açılır. Dolu ve kapalı krallıklara yeni oyuncu girmez, içindekiler oynamaya devam eder."),
    owner ? el("button", { class: "primary", onclick: () => {
      if (!confirm("Yeni krallık şimdi açılsın mı? Açık olan krallık dolu sayılır ve yeni oyuncular yeni krallığa girer.")) return;
      api("kingdoms/open", { method: "POST" }).then((k) => { toast(`Krallık #${k.number} açıldı.`); route(); }, (e) => toast(e.message, true));
    } }, "Yeni krallık aç") : null,
    el("table", {},
      el("thead", {}, el("tr", {}, ["#", "Ad", "Durum", "Üye", "Aktif (7 gün)", "Üye sınırı", "Açık kalma (gün, 0 = sınırsız)", "Açılış", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, rows.map((k) => {
        const status = el("select", { disabled: !owner }, ["open", "full", "closed"].map((s) => el("option", { value: s }, STATUS_TR[s])));
        status.value = k.status;
        const cap = el("input", { type: "number", min: "1", value: k.playerCap, disabled: !owner, style: "width:7em" });
        const days = el("input", { type: "number", min: "0", value: k.openDays, disabled: !owner, style: "width:6em" });
        const name = el("input", { value: k.name || "", placeholder: `Krallık #${k.number}`, disabled: !owner });
        return el("tr", {},
          el("td", { class: "mono" }, `#${k.number}`),
          el("td", {}, name),
          el("td", {}, status),
          el("td", {}, fmtNum(k.members)),
          el("td", {}, fmtNum(k.active)),
          el("td", {}, cap),
          el("td", {}, days),
          el("td", {}, fmtDate(k.openedAt)),
          el("td", {}, owner ? el("button", { onclick: () => save(k, { status: status.value, playerCap: Number(cap.value), openDays: Number(days.value), name: name.value }) }, "Kaydet") : ""));
      }))));
}

async function liveops(root) {
  const s = await api("liveops");
  const maintenance = el("select", {}, el("option", { value: "false" }, "Kapalı"), el("option", { value: "true" }, "Açık"));
  maintenance.value = String(s.maintenance);
  const message = el("input", { value: s.maintenanceMessage, placeholder: "Bakım mesajı (oyuncular görür)" });
  const announcement = el("textarea", { class: "short" }, s.announcement);
  const latest = el("input", { value: s.latestClientVersion || "", placeholder: "ör. 1.2.0 (boş = sunucu ayarı)" });
  const minimum = el("input", { value: s.minClientVersion || "", placeholder: "ör. 1.1.0 (boş = sunucu ayarı)" });
  const updateUrl = el("input", { value: s.updateUrl || "", placeholder: "https://hadal.cicibyte.com/download/hadal.apk" });
  render(root, 
    el("h1", {}, "Canlı Operasyon"),
    el("div", { class: "card" },
      el("div", { class: "row" }, el("label", {}, "Bakım modu", maintenance), el("label", {}, "Bakım mesajı", message)),
      el("label", {}, "Açılış ekranı duyurusu (boş = yok)", announcement),
      el("p", { class: "muted" }, "Bakım açıkken yeni bağlantılar beklemeye alınır; değişiklik birkaç saniye içinde tüm istemcilere yansır."),
      el("h2", {}, "Uygulama güncellemesi (OTA)"),
      el("div", { class: "row" }, el("label", {}, "En yeni sürüm", latest), el("label", {}, "En düşük izinli sürüm", minimum)),
      el("label", {}, "İndirme adresi", updateUrl),
      el("p", { class: "muted" }, "En yeni sürümden eski oyunculara güncelleme önerilir; en düşük sürümün altındakiler güncellemeden oynayamaz. APK'yı önce kale'ye yükle, sonra sürümü burada yayınla."),
      can("gm") ? el("button", {
        class: "primary",
        onclick: () => api("liveops", { method: "PUT", body: {
          maintenance: maintenance.value === "true", maintenanceMessage: message.value, announcement: announcement.value,
          latestClientVersion: latest.value.trim(), minClientVersion: minimum.value.trim(), updateUrl: updateUrl.value.trim() } })
          .then(() => toast("Kaydedildi."), (e) => toast(e.message, true)),
      }, "Kaydet") : null));
}

async function balance(root) {
  const current = await api("catalog");
  const versions = await api("catalog/versions");
  const data = JSON.parse(current.json);
  const editable = can("owner");
  const num = (value, onChange, step = "1") => {
    const input = el("input", { type: "number", step, value, disabled: !editable });
    input.addEventListener("change", () => onChange(Number(input.value)));
    return input;
  };
  const amountCells = (list) => RESOURCES.map((r) => {
    const entry = (list || []).find((a) => a.resource === r);
    return el("td", {}, num(entry ? entry.amount : "", (v) => {
      const at = list.findIndex((a) => a.resource === r);
      if (!v) { if (at >= 0) list.splice(at, 1); } else if (at >= 0) list[at].amount = v; else list.push({ resource: r, amount: v });
    }));
  });

  const p = data.progression;
  const raw = el("textarea", {}, JSON.stringify(data, null, 2));
  const note = el("input", { placeholder: "Değişiklik notu (zorunlu değil)" });

  async function publish(json) {
    const result = await api("catalog", { method: "PUT", body: { json, note: note.value } });
    toast(`Yayınlandı: v${result.version}. Tüm oyunculara hemen uygulandı.`);
    route();
  }

  render(root, 
    el("h1", {}, "Denge · Seviyeler ", el("span", { class: "muted" }, `(yayındaki sürüm v${current.version})`)),
    editable ? null : el("p", { class: "warn" }, "Yalnızca 'Sahip' rolü değişiklik yayınlayabilir."),
    el("h2", {}, "Seviye ilerlemesi"),
    el("div", { class: "row" },
      el("label", {}, "En yüksek seviye", num(p.maxLevel, (v) => (p.maxLevel = v))),
      el("label", {}, "Maliyet çarpanı / seviye", num(p.costGrowth, (v) => (p.costGrowth = v), "0.01")),
      el("label", {}, "Süre çarpanı / seviye", num(p.timeGrowth, (v) => (p.timeGrowth = v), "0.01")),
      el("label", {}, "Ücretsiz bitirme (sn)", num(p.freeFinishSeconds, (v) => (p.freeFinishSeconds = v))),
      el("label", {}, "İnşaatçı sayısı", num(p.builderSlots, (v) => (p.builderSlots = v)))),
    el("h2", {}, "Binalar · 1. seviye maliyeti ve süresi"),
    el("table", {},
      el("thead", {}, el("tr", {}, el("th", {}, "Bina"), el("th", {}, "Süre (sn)"), RESOURCES.map((r) => el("th", {}, RESOURCE_TR[r])))),
      el("tbody", {}, data.buildings.map((b) => {
        b.buildCost = b.buildCost || [];
        return el("tr", {}, el("td", {}, b.displayName), el("td", {}, num(b.buildSeconds || 0, (v) => (b.buildSeconds = v))), amountCells(b.buildCost));
      }))),
    el("h2", {}, "Binalar · üretim (tik başına, 1. seviye)"),
    el("table", {},
      el("thead", {}, el("tr", {}, el("th", {}, "Bina"), RESOURCES.map((r) => el("th", {}, RESOURCE_TR[r])))),
      el("tbody", {}, data.buildings.map((b) => {
        b.production = b.production || [];
        return el("tr", {}, el("td", {}, b.displayName), amountCells(b.production));
      }))),
    editable ? el("div", { class: "row" }, note,
      el("button", { class: "primary", onclick: () => publish(JSON.stringify(data, null, 2)).catch((e) => toast(e.message, true)) }, "Tablodaki değişiklikleri yayınla")) : null,
    el("h2", {}, "Gelişmiş: ham katalog JSON"),
    raw,
    editable ? el("div", { class: "row" },
      el("button", { onclick: () => publish(raw.value).catch((e) => toast(e.message, true)) }, "JSON'u yayınla")) : null,
    el("h2", {}, "Sürüm geçmişi"),
    el("table", {},
      el("thead", {}, el("tr", {}, ["Sürüm", "Tarih", "Yayınlayan", "Not", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, versions.map((v) => el("tr", {},
        el("td", {}, "v" + v.version), el("td", {}, fmtDate(v.createdAt)), el("td", {}, v.createdBy), el("td", { class: "muted" }, v.note),
        el("td", {}, editable && v.version !== current.version ? el("button", {
          onclick: () => api(`catalog/${v.version}/restore`, { method: "POST" }).then((r) => { toast(`v${v.version} geri yüklendi (yeni sürüm v${r.version}).`); route(); }, (e) => toast(e.message, true)),
        }, "Geri yükle") : ""))))));
}

const REPORT_TR = { Spam: "Spam", Harassment: "Taciz", Hate: "Nefret söylemi", Sexual: "Cinsel içerik", Other: "Diğer" };

async function chat(root, arg) {
  const showAll = arg === "all";
  const [rows, reports] = await Promise.all([api("chat?channel=world"), api("chat/reports" + (showAll ? "?all=true" : ""))]);
  const resolve = (r) => {
    const note = prompt("Çözüm notu (ör. uyarıldı, susturuldu, işlem gerekmedi):", "");
    if (note === null) return;
    api(`chat/reports/${r.id}/resolve`, { method: "POST", body: { resolution: note } }).then(() => { toast("Şikâyet kapatıldı."); route(); }, (e) => toast(e.message, true));
  };
  render(root, el("h1", {}, "Sohbet"),
    el("h2", {}, `Oyuncu şikâyetleri (${reports.length}${showAll ? ", tümü" : " açık"})`),
    el("p", { class: "muted" }, "Oyun içindeki Şikâyet Et düğmesinden gelir; mesajın bir kopyası saklanır. ",
      el("a", { href: showAll ? "#/chat" : "#/chat/all" }, showAll ? "Yalnız açık olanlar" : "Kapatılanları da göster")),
    reports.length === 0 ? el("p", { class: "muted" }, "Bekleyen şikâyet yok.") : el("table", {},
      el("thead", {}, el("tr", {}, ["Zaman", "Şikâyet eden", "Şikâyet edilen", "Neden", "Mesaj", "Durum", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, reports.map((r) => el("tr", {},
        el("td", {}, fmtDate(r.createdAt)),
        el("td", {}, r.reporterName, el("div", { class: "mono muted" }, r.reporterId)),
        el("td", {}, r.playerName, el("div", { class: "mono muted" }, r.playerId)),
        el("td", {}, REPORT_TR[r.reason] || r.reason),
        el("td", {}, r.messageId === "0" ? el("span", { class: "muted" }, "(oyuncu şikâyeti)") : r.text, r.channel ? el("div", { class: "mono muted" }, r.channel) : null),
        el("td", {}, r.resolvedAt ? el("span", { class: "pill on" }, `${r.resolvedBy}: ${r.resolution || "kapatıldı"}`) : el("span", { class: "pill off" }, "Açık")),
        el("td", {}, r.resolvedAt ? "" : el("button", { onclick: () => resolve(r) }, "Kapat")))))),
    el("h2", {}, "Dünya kanalı"),
    el("p", { class: "muted" }, "Son 50 mesaj, en yenisi üstte. Silinen mesaj tüm oyuncuların ekranından kalkar."),
    el("table", {},
      el("thead", {}, el("tr", {}, ["Zaman", "Oyuncu", "Mesaj", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, rows.map((m) => el("tr", {},
        el("td", {}, fmtDate(m.sentAt)),
        el("td", {}, (m.allianceTag ? `[${m.allianceTag}] ` : "") + (m.senderName || "sistem")),
        el("td", {}, m.text),
        el("td", {}, el("button", {
          onclick: () => api(`chat/${m.id}`, { method: "DELETE" }).then(() => { toast("Mesaj silindi."); route(); }, (e) => toast(e.message, true)),
        }, "Sil")))))));
}

async function audit(root) {
  const rows = await api("audit");
  render(root, el("h1", {}, "Denetim Kaydı"), el("table", {},
    el("thead", {}, el("tr", {}, ["Zaman", "Yönetici", "İşlem", "Hedef", "Ayrıntı", "IP"].map((h) => el("th", {}, h)))),
    el("tbody", {}, rows.map((e) => el("tr", {},
      el("td", {}, fmtDate(e.at)), el("td", {}, e.admin), el("td", { class: e.action.endsWith("failed") ? "bad" : "" }, e.action),
      el("td", { class: "mono" }, e.target), el("td", { class: "muted" }, e.details), el("td", { class: "mono" }, e.ip))))));
}

async function admins(root) {
  const rows = await api("admins");
  const username = el("input", { placeholder: "kullanıcı adı" });
  const role = el("select", {}, Object.entries(ROLE_TR).map(([k, v]) => el("option", { value: k }, v)));
  role.value = "gm";
  const result = el("div");
  render(root, 
    el("h1", {}, "Yöneticiler"),
    el("div", { class: "card" }, el("div", { class: "row" }, el("label", {}, "Kullanıcı adı", username), el("label", {}, "Rol", role),
      el("button", {
        class: "primary",
        onclick: () => api("admins", { method: "POST", body: { username: username.value.trim(), role: role.value } }).then((r) => {
          result.replaceChildren(el("div", { class: "secret" },
            el("div", {}, "Bu bilgiler YALNIZCA BİR KEZ gösterilir. Güvenli bir kanalla ilet:"),
            el("div", {}, `Kullanıcı: ${r.username}`), el("div", {}, `Şifre: ${r.password}`),
            r.totpSecret ? el("div", {}, `2FA anahtarı: ${r.totpSecret}`) : null));
        }, (e) => toast(e.message, true)),
      }, "Yönetici ekle")), result),
    el("table", {},
      el("thead", {}, el("tr", {}, ["Kullanıcı", "Rol", "Durum", "Son giriş", ""].map((h) => el("th", {}, h)))),
      el("tbody", {}, rows.map((a) => el("tr", {},
        el("td", {}, a.username), el("td", {}, ROLE_TR[a.role] || a.role),
        el("td", {}, a.disabled ? el("span", { class: "pill off" }, "Kapalı") : el("span", { class: "pill on" }, "Aktif")),
        el("td", {}, fmtDate(a.lastLoginAt)),
        el("td", {}, a.username === state.user.username ? "" : el("button", {
          onclick: () => api(`admins/${a.id}/disabled`, { method: "POST", body: { disabled: !a.disabled } }).then(() => route(), (e) => toast(e.message, true)),
        }, a.disabled ? "Aç" : "Kapat")))))));
}

// ---------------------------------------------------------------- Boot
$("#login-form").addEventListener("submit", login);
$("#logout").addEventListener("click", logout);
window.addEventListener("hashchange", route);
start();
