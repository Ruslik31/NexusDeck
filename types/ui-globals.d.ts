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
