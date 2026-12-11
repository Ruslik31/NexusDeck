const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");

// Same as the app (FreeSlowDownload.LoadInstantScript): the file is one expression, used as "(src)(args)".
const src = fs.readFileSync("ui/instant-download.js", "utf8").trimEnd().replace(/;$/, "");
const plain = (v) => JSON.parse(JSON.stringify(v));

function makeEnv(overrides = {}) {
  const doc = {
    title: "SkyUI at Skyrim Special Edition Nexus",
    querySelector: () => null,
    ...overrides.document,
  };
  return {
    location: { hostname: "www.nexusmods.com", ...overrides.location },
    document: doc,
    fetch:
      overrides.fetch ||
      (async () => {
        throw new Error("unexpected fetch");
      }),
    URLSearchParams,
    AbortSignal,
  };
}

test("posts fid and game_id to GenerateDownloadUrl and returns url", async () => {
  let called = null;
  const fn = vm.runInNewContext(
    src,
    makeEnv({
      fetch: async (url, init) => {
        called = { url, init };
        return {
          ok: true,
          text: async () =>
            JSON.stringify({ url: "https://cf-files.nexusmods.com/cdn/1704/12604/SkyUI.7z?md5=abc&expires=123" }),
        };
      },
    }),
  );
  const res = plain(await fn(54321, "1704"));
  assert.deepEqual(res, {
    status: "ok",
    url: "https://cf-files.nexusmods.com/cdn/1704/12604/SkyUI.7z?md5=abc&expires=123",
  });
  assert.equal(called.url, "/Core/Libs/Common/Managers/Downloads?GenerateDownloadUrl");
  assert.equal(called.init.method, "POST");
  assert.equal(called.init.credentials, "same-origin");
  assert.equal(called.init.redirect, "error");
  assert.equal(called.init.headers["Content-Type"], "application/x-www-form-urlencoded; charset=UTF-8");
  assert.equal(called.init.headers["X-Requested-With"], "XMLHttpRequest");
  assert.equal(called.init.body, "fid=54321&game_id=1704");
});

test("falls back to #section.modpage data-game-id when gameId is empty", async () => {
  let body = "";
  const fn = vm.runInNewContext(
    src,
    makeEnv({
      document: {
        title: "Mod page",
        querySelector: (q) =>
          q === "#section.modpage" ? { getAttribute: (a) => (a === "data-game-id" ? "3333" : null) } : null,
      },
      fetch: async (_url, init) => {
        body = init.body;
        return { ok: true, text: async () => '{"url":"https://cf-files.nexusmods.com/file.zip"}' };
      },
    }),
  );
  const res = plain(await fn(99, ""));
  assert.equal(res.status, "ok");
  assert.equal(body, "fid=99&game_id=3333");
});

test("detects cloudflare challenge, login form, and off-origin host", async () => {
  const challengeFn = vm.runInNewContext(
    src,
    makeEnv({
      document: { title: "Just a moment...", querySelector: () => null },
    }),
  );
  assert.deepEqual(plain(await challengeFn(1, "1704")), { status: "challenge" });

  const loginFn = vm.runInNewContext(
    src,
    makeEnv({
      document: { title: "Sign in", querySelector: (q) => (q === 'input[type="password"]' ? {} : null) },
    }),
  );
  assert.deepEqual(plain(await loginFn(1, "1704")), { status: "login" });

  const hostFn = vm.runInNewContext(
    src,
    makeEnv({
      location: { hostname: "users.nexusmods.com" },
    }),
  );
  assert.deepEqual(plain(await hostFn(1, "1704")), { status: "login" });
});

test("handles http errors and empty or invalid json response", async () => {
  const httpErrFn = vm.runInNewContext(
    src,
    makeEnv({
      fetch: async () => ({ ok: false, status: 403 }),
    }),
  );
  assert.deepEqual(plain(await httpErrFn(1, "1704")), { status: "http_error", code: 403 });

  const noUrlFn = vm.runInNewContext(
    src,
    makeEnv({
      fetch: async () => ({ ok: true, text: async () => '{"url":false,"message":"Login required"}' }),
    }),
  );
  assert.deepEqual(plain(await noUrlFn(1, "1704")), { status: "no_url", message: "Login required" });

  const htmlRespFn = vm.runInNewContext(
    src,
    makeEnv({
      fetch: async () => ({ ok: true, text: async () => "<html>not json</html>" }),
    }),
  );
  assert.deepEqual(plain(await htmlRespFn(1, "1704")), { status: "no_url", message: "" });
});

test("supports exact Runtime.evaluate IIFE call form", async () => {
  const res = plain(
    await vm.runInNewContext(
      `(${src})(777, "1704")`,
      makeEnv({
        fetch: async () => ({ ok: true, text: async () => '{"url":"https://cf-files.nexusmods.com/a.7z"}' }),
      }),
    ),
  );
  assert.deepEqual(res, { status: "ok", url: "https://cf-files.nexusmods.com/a.7z" });
});

test("manager reads the NXM already issued in the page without requesting a CDN URL", async () => {
  const link = "nxm://skyrimspecialedition/mods/12604/files/54321?key=test&expires=9999999999&user_id=1";
  for (const selector of ["[data-download-url]", "#dl_link"]) {
    const fn = vm.runInNewContext(
      src,
      makeEnv({
        document: { querySelectorAll: (q) => (q === selector ? [{ value: link, getAttribute: () => link }] : []) },
      }),
    );
    assert.deepEqual(plain(await fn(54321, "", true)), { status: "ok", url: link });
  }
});
test("manager does not fetch or turn a CDN link into an NXM", async () => {
  const fn = vm.runInNewContext(
    src,
    makeEnv({
      document: { querySelectorAll: () => [{ getAttribute: () => "https://cf-files.nexusmods.com/file.zip" }] },
    }),
  );
  assert.deepEqual(plain(await fn(54321, "", true)), { status: "no_url" });
});

test("manager reads the current download component before any click and ignores other files", async () => {
  const url = "nxm://skyrimspecialedition/mods/202257/files/852922?key=TEST_SAMPLE_KEY&expires=9999999999&user_id=1";
  const node = (id, link, manager = "true") => ({
    getAttribute: (name) => ({ "file-id": id, "download-url": link, "is-nmm-download": manager })[name] ?? null,
  });
  const doc = {
    querySelectorAll: (q) =>
      q === "mod-file-download[is-nmm-download][file-id][download-url]"
        ? [
            node("852923", url),
            node("852922", url, "false"),
            node("852922", "https://cf-files.nexusmods.com/file.zip"),
            node("852922", url),
          ]
        : [],
  };
  const fn = vm.runInNewContext(src, makeEnv({ document: doc }));
  assert.deepEqual(plain(await fn(852922, "", true)), { status: "ok", url });
  assert.equal((await fn(1234, "", true)).status, "no_url");
});
