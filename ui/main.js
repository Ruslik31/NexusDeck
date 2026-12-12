"use strict";
// The page's only module entry (index.html). Each import below runs that module's top level once,
// dependencies first. deck.js, catalog.js and the feature modules around them import each other
// in a cycle, so a module in it can run before the cycle modules it imports. Their top level
// therefore only declares, wires DOM events and subscribes to the bridge, and
// tests/js/test-module-graph.cjs checks that it reads nothing from the cycle except function
// declarations, without calling them. Startup that reaches across modules waits for startDeck(),
// after every import has run.
import "./bridge.js";
import "./deck-locale.js";
import "./deck-storage.js";
import "./deck-layout.js";
import "./deck-game-order.js";
import "./deck-sidebar.js";
import "./viewing-history.js";
import "./nexus-description.js";
import "./nexus-sections.js";
import "./deck-translation.js";
import "./catalog.js";
import "./mod-relations.js";
import "./deck-links.js";
import "./mod-dependencies.js";
import "./catalog-authors.js";
import "./nexus-filter-link.js";
import "./catalog-filters.js";
import "./collection-markdown.js";
import "./collection-downloads.js";
import "./collections.js";
import "./deck-navigation.js";
import { startDeck } from "./deck.js";

startDeck();
