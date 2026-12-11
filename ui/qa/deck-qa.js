"use strict";
// Loaded only in QA builds (see tests/Native/QaScripts.cs); runs before the app scripts and uses their globals when called.
window.qa = () => {
  const tests = {
    demo: state.demo && state.entries.length === 6,
    cards: document.querySelectorAll(".card").length === 6,
  };
  $("search").value = "skyui";
  draw();
  tests.search = document.querySelectorAll(".card").length === 1;
  $("search").value = "";
  view = "updates";
  draw();
  tests.updates = document.querySelectorAll(".card").length === 3;
  view = "library";
  game = "cyberpunk2077";
  draw();
  tests.game = document.querySelectorAll(".card").length === 2;
  game = "";
  setLayout("list");
  tests.list = $("cards").classList.contains("list");
  setLayout("grid");
  $("cards").querySelector(".name")?.click();
  tests.details = $("dialog").open;
  $("dialog").close();
  settings();
  tests.key = $("dialog").querySelector("input").type === "password";
  $("dialog").close();
  paint();
  return tests;
};
