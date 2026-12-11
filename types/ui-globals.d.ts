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
