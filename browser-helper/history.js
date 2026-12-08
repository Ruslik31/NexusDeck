(async () => {
  const err = message => ({entries:[], message});
  try {
    const res = await fetch('/Core/Libs/Common/Managers/Mods?GetDownloadHistory',
      {credentials:'same-origin', redirect:'error', signal:AbortSignal.timeout(18000)});
    if (!res.ok) return err('Nexus не отдал историю. Проверь вход в аккаунт и попробуй снова.');
    const data = await res.json();
    if (!Array.isArray(data.data)) return err('Nexus вернул неожиданный формат истории.');
    if (!data.data.length) return err('В истории пока нет загрузок.');
    if(data.data.length>10000)return err('Этот файл слишком большой для истории Nexus Deck.');
    const out = new Map(), parser = new DOMParser();
    for (const row of data.data) {
      if (!Array.isArray(row)) continue;
      const uid = String(row[14] ?? ''), game = String(row[9] ?? '').toLowerCase();
      if (!/^\d{1,22}$/.test(uid) || !/^[a-z0-9][a-z0-9_-]{0,80}$/.test(game) || out.has(uid)) continue;
      const html = parser.parseFromString(String(row[1] ?? ''),'text/html');
      const name = html.body.textContent.trim().slice(0,180) || 'Мод '+uid;
      let modId = 0;
      for (const a of html.querySelectorAll('a[href]')) {
        try {
          const u = new URL(a.getAttribute('href'),location.origin);
          const m = u.pathname.match(/\/mods\/(\d+)\/?$/);
          if(u.hostname==='www.nexusmods.com' && m && Number(m[1])<=2147483647) { modId=Number(m[1]);break; }
        } catch {}
      }
      out.set(uid,{uid,game,name,modId});
    }
    return out.size?{entries:[...out.values()]}:err('Формат истории изменился: не удалось распознать записи.');
  } catch {
    return err('История не загрузилась. Убедись, что на сайте открыт твой аккаунт.');
  }
})()