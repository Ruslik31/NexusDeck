using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyCollectionArchives(Dictionary<string, bool> report, CollectionDetail detail)
    {
        using var sample = JsonDocument.Parse(
            """
            {"files":[{"file_id":17,"name":"Main","category_id":4},{"file_id":18,"name":"Main","category_id":1},{"file_id":29,"name":"Different optional","category_id":3}],"file_updates":[{"old_file_id":17,"new_file_id":18}]}
            """
        );
        using var ambiguous = JsonDocument.Parse(
            """
            {"files":[{"file_id":18,"name":"Main","category_id":1},{"file_id":29,"name":"Different optional","category_id":3}],"file_updates":[{"old_file_id":17,"new_file_id":18},{"old_file_id":17,"new_file_id":29}]}
            """
        );
        report["collectionFollowsFileUpdate"] =
            CollectionNextFile(17, "Main", sample.RootElement) == 18
            && CollectionNextFile(29, "Different optional", sample.RootElement) == 29;
        report["collectionRejectsAmbiguousUpdate"] =
            CollectionNextFile(17, "Main", ambiguous.RootElement) == 0
            && CollectionNextFile(16, "Other", sample.RootElement) == 0;
        var exact = new CollectionItem("100", "test", 21, 17, "Main", "Main", "1", false, "exact", "", "ARCHIVED", 12);
        report["collectionExactDoesNotUpgrade"] =
            CollectionPinnedFile(exact)?.id == 17
            && CollectionPinnedFile(exact with { updatePolicy = "prefer" }) is null;
        var optional = exact with { uid = "101", optional = true, fileId = 29 };
        report["collectionKeepsOrderingAndOptional"] =
            OrderedDownloadItems([exact, optional, exact], true).Select(x => x.fileId).SequenceEqual([17, 29])
            && OrderedDownloadItems([exact, optional], false).Length == 1;
        report["liveRevisionHasFileMetadata"] = detail.selected.items.Any(x =>
            x.category.Length > 0 && x.bytes > 0 && x.modId > 0 && x.fileId > 0
        );
        var temp = Path.Combine(Path.GetTempPath(), "nd-archive-qa-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = PrepareCollectionFolder(temp, detail);
            var job = new Transfer("known-test", "fixture", "1") { CollectionFolder = dir };
            byte[] content = [0x50, 0x4b, 3, 4, 0x88, 0x01];
            using var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            answer.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
            {
                FileName = "Verified QA Archive.zip",
            };
            var file = new NexusFile(200, "Fixture", "1", "MAIN", 0, content.Length, false, []);
            await DownloadFromCdnResponse(
                answer,
                new Uri("https://media.nexusmods.com/sample.zip"),
                file,
                job,
                default
            );
            var archive = new FileInfo(Path.Combine(dir, job.Message));
            report["archivesWrittenToCollectionWithoutExtracting"] =
                job.Status == "complete"
                && archive.Exists
                && archive.Length == content.Length
                && Directory.GetFiles(dir).Length == 1;
            var receipt = new CollectionArchive("test:200", 200, archive.Name, archive.Length);
            SaveCollectionReceipt(dir, detail, [receipt]);
            var read = ReadCollectionReceipt(dir, detail);
            report["collectionCanResumeVerifiedArchives"] =
                read.Count == 1
                && ExistingCollectionArchive(dir, read[0])
                && !ExistingCollectionArchive(dir, read[0] with { bytes = 1 })
                && !ExistingCollectionArchive(dir, read[0] with { name = @"..\evil.zip" });
            report["collectionFolderSafe"] =
                Path.GetFullPath(dir)
                    .StartsWith(
                        Path.GetFullPath(temp) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase
                    )
                && !SafeCollectionFolderPart("../CON").Contains('/')
                && SafeCollectionFolderPart("CON") == "_CON";
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, true);
        }
    }
}
