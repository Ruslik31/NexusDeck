// Names the host and vendor scripts provide to the page; used only by `npx tsc -p jsconfig.json`.
interface WebViewMessageEvent extends MessageEvent {
  data: any;
}
interface Window {
  chrome?: {
    webview?: {
      postMessage(message: unknown): void;
      addEventListener(type: "message", listener: (e: WebViewMessageEvent) => void): void;
      removeEventListener(type: "message", listener: (e: WebViewMessageEvent) => void): void;
    };
  };
  /** Set by src/App/LocaleBridge.cs before the page scripts run. */
  __nexusDeckLocale?: any;
  /** Set by src/App/DeckStorage.cs before the page scripts run. */
  __nexusDeckStorage?: any;
  [name: string]: any;
}
/** ui/vendor/markdown-it-15.0.3.min.js */
declare function markdownit(options?: any): any;
/** ui/mod-dependencies.js assigns it to window. */
declare var DeckDependencies: any;
// ES modules that also publish their API on the global object for the classic scripts.
declare var DeckBridge: typeof import("../ui/bridge.js").DeckBridge;
declare var DeckLocale: typeof import("../ui/deck-locale.js").DeckLocale;
declare var t: typeof import("../ui/deck-locale.js").t;
declare var DeckGameOrder: typeof import("../ui/deck-game-order.js").DeckGameOrder;
declare var NexusFilterLink: typeof import("../ui/nexus-filter-link.js").NexusFilterLink;
declare var NexusDescription: typeof import("../ui/nexus-description.js").NexusDescription;
declare var CollectionMarkdown: typeof import("../ui/collection-markdown.js").CollectionMarkdown;
// Published with publish() from ui/deck-globals.js.
declare const DeckDiskStorage: typeof import("../ui/deck-storage.js").DeckDiskStorage;
declare const layoutPrefs: typeof import("../ui/deck-layout.js").layoutPrefs;
declare const rememberLayout: typeof import("../ui/deck-layout.js").rememberLayout;
declare const updateModWindow: typeof import("../ui/deck-layout.js").updateModWindow;
declare const hideZoomTip: typeof import("../ui/deck-layout.js").hideZoomTip;
declare const setDeckZoom: typeof import("../ui/deck-layout.js").setDeckZoom;
declare const modResizeHandles: typeof import("../ui/deck-layout.js").modResizeHandles;
declare const deckLayoutSettings: typeof import("../ui/deck-layout.js").deckLayoutSettings;
declare const nativeSection: typeof import("../ui/nexus-sections.js").nativeSection;
declare const clearInlineNexus: typeof import("../ui/nexus-sections.js").clearInlineNexus;
declare const cancelNativeSection: typeof import("../ui/nexus-sections.js").cancelNativeSection;
declare const mountNativeSection: typeof import("../ui/nexus-sections.js").mountNativeSection;
declare const readMedia: typeof import("../ui/nexus-sections.js").readMedia;
declare const showNexusVideo: typeof import("../ui/nexus-sections.js").showNexusVideo;
declare const DeckTranslation: typeof import("../ui/deck-translation.js").DeckTranslation;
declare const deckLinkRoutes: typeof import("../ui/deck-links.js").deckLinkRoutes;
declare const deckLinkChoice: typeof import("../ui/deck-links.js").deckLinkChoice;
declare const dismissDeckLink: typeof import("../ui/deck-links.js").dismissDeckLink;
declare const offerDeckLink: typeof import("../ui/deck-links.js").offerDeckLink;
