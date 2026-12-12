// Bodies of the UI requests the host reads into records (src/Bridge/Messages.cs); used only by
// `npm run typecheck`. tests/js/test-bridge-contract.cjs checks that each interface matches its record.
// Replies are not typed here: their data is whatever the handler returns, or its failure shape.

interface ModRelationsRequest {
  uid?: string;
  kind?: string;
  page?: number | string;
  term?: string;
}

interface NexusSectionRequest {
  uid?: string;
  tab?: string;
  page?: number | string;
  item?: number | string;
  fresh?: string;
}

interface ModTranslationResolveRequest {
  uid?: string;
  game?: string;
  modId?: number | string;
}

interface DeckLinkRequest {
  url?: string;
}

interface CatalogAuthorRequest {
  name?: string;
}

interface CatalogGamesRequest {
  term?: string;
  offset?: number | string;
  sort?: string;
}

interface CatalogCategoriesRequest {
  game?: string;
}

interface CatalogDetailsRequest {
  uid?: string;
}

interface CatalogFilesRequest {
  uid?: string;
}

interface CollectionSearchRequest {
  game?: string;
  term?: string;
  sort?: string;
  page?: number | string;
  uid?: string;
  adult?: string;
}

interface CollectionDetailRequest {
  game?: string;
  slug?: string;
  revision?: number | string;
  adult?: string;
}

interface CollectionGamesRequest {
  term?: string;
}

interface WebSettingsRequest {
  entries?: unknown;
}

interface ViewingHistoryWriteRequest {
  rows?: unknown;
}

interface TranslateBlocksRequest {
  language?: string;
  blocks?: unknown;
}

interface CatalogSearchRequest {
  game?: string;
  term?: string;
  category?: string;
  tag?: string;
  sort?: string;
  page?: number | string;
  mode?: string;
  credited?: string;
  authorId?: number | string;
  advanced?: unknown;
}

interface CatalogSearchLinkRequest {
  kind?: string;
  url?: string;
  memberId?: number | string;
  domain?: string;
}

interface DependencyPlanRequest {
  plan?: string;
  uid?: string;
  fileId?: number | string;
}

interface DependencyFetchRequest {
  plan?: string;
  selected?: unknown;
  includeMain?: boolean;
}

interface TrackedModsRequest {
  refresh?: string;
}

interface SiteFileMarksRequest {
  uid?: string;
}

interface DownloadLatestRequest {
  uid?: string;
  mode?: string;
}

/** Request action → body. An action without a record takes no body. */
interface BridgeRequests {
  importWebSettings: WebSettingsRequest;
  writeWebSettings: WebSettingsRequest;
  writeViewingHistory: ViewingHistoryWriteRequest;
  translateBlocks: TranslateBlocksRequest;
  catalogSearch: CatalogSearchRequest;
  catalogGames: CatalogGamesRequest;
  catalogCategories: CatalogCategoriesRequest;
  catalogDetails: CatalogDetailsRequest;
  catalogFiles: CatalogFilesRequest;
  dependencyPlan: DependencyPlanRequest;
  dependencyFetch: DependencyFetchRequest;
  catalogSearchLink: CatalogSearchLinkRequest;
  trackedGames: Record<string, never>;
  trackedMods: TrackedModsRequest;
  siteFileMarks: SiteFileMarksRequest;
  downloadLatest: DownloadLatestRequest;
  collectionSearch: CollectionSearchRequest;
  modCollections: CollectionSearchRequest;
  collectionDetails: CollectionDetailRequest;
  collectionGamesSearch: CollectionGamesRequest;
  catalogAuthor: CatalogAuthorRequest;
  modTranslationResolve: ModTranslationResolveRequest;
  resolveDeckLink: DeckLinkRequest;
  modRelations: ModRelationsRequest;
  loadNexusSection: NexusSectionRequest;
}
