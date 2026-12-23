using DimonSmart.LocalVectorSearchMcp.Core.Configuration;
using DimonSmart.LocalVectorSearchMcp.Core.Embeddings;
using DimonSmart.LocalVectorSearchMcp.Core.Markdown;
using DimonSmart.LocalVectorSearchMcp.Core.Storage;
using Microsoft.Data.Sqlite;

namespace DimonSmart.LocalVectorSearchMcp.Infrastructure.Storage;

public sealed class SqliteDocumentIndexStore(
    SqliteConnectionFactory factory,
    LocalVectorSearchMcpConfig config,
    SqliteDocumentDeletionService deletionService) : IDocumentIndexStore
{
    private int EffectiveEmbeddingDimensions => config.Embedding.EffectiveDimensions;

    public async Task<IReadOnlyDictionary<string, string>> GetDocumentHashesAsync(CancellationToken cancellationToken)
    {
        await using var db = factory.Open();
        var command = db.CreateCommand();
        command.CommandText = "select path, source_hash from documents";
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) result[reader.GetString(0)] = reader.GetString(1);
        return result;
    }

    public async Task SaveDocumentIndexAsync(
        MarkdownSourceDocument document,
        IReadOnlyList<MarkdownElement> elements,
        IReadOnlyList<MarkdownChunk> chunks,
        IReadOnlyList<EmbeddingVector> vectors,
        CancellationToken cancellationToken)
    {
        if (config.Embedding.Enabled && chunks.Count != vectors.Count)
        {
            throw new EmbeddingProviderException("Embedding count does not match chunk count.");
        }

        if (!config.Embedding.Enabled && vectors.Count != 0)
        {
            throw new EmbeddingProviderException("Lexical-only index does not accept embedding vectors.");
        }

        var invalidVector = vectors.FirstOrDefault(vector => vector.Values.Length != EffectiveEmbeddingDimensions);
        if (invalidVector is not null)
        {
            throw new EmbeddingProviderException(
                $"Embedding dimension mismatch. Expected {EffectiveEmbeddingDimensions}, got {invalidVector.Values.Length}.");
        }

        await using var db = factory.Open();
        if (config.Embedding.Enabled) SqliteVectorExtensionLoader.Load(db);
        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken);
        var oldId = await db.ScalarLongAsync(
            "select id from documents where path = $path",
            [("$path", document.RelativePath)],
            cancellationToken,
            transaction);
        if (oldId is not null)
        {
            await deletionService.DeleteDocumentByIdAsync(db, oldId.Value, cancellationToken, transaction);
        }

        var insertDocument = db.CreateCommand();
        insertDocument.Transaction = transaction;
        insertDocument.CommandText = "insert into documents(path,content_hash,source_hash,markdown,last_write_time_utc,indexed_at_utc) values($path,$hash,$sourceHash,$md,$lw,$idx); select last_insert_rowid();";
        insertDocument.AddParameter("$path", document.RelativePath);
        insertDocument.AddParameter("$hash", document.ContentHash);
        insertDocument.AddParameter("$sourceHash", document.SourceHash);
        insertDocument.AddParameter("$md", document.Markdown);
        insertDocument.AddParameter("$lw", document.LastWriteTimeUtc.ToString("O"));
        insertDocument.AddParameter("$idx", DateTimeOffset.UtcNow.ToString("O"));
        var documentId = (long)(await insertDocument.ExecuteScalarAsync(cancellationToken))!;

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            var command = db.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "insert into elements(document_id,pointer,kind,text,start_line,end_line,source_start,source_length,self_hash,subtree_hash,heading_path,ordinal) values($doc,$ptr,$kind,$text,$start,$end,$sourceStart,$sourceLength,$selfHash,$subtreeHash,$heading,$ord)";
            command.AddParameter("$doc", documentId);
            command.AddParameter("$ptr", element.Pointer.Value);
            command.AddParameter("$kind", element.Kind.ToString());
            command.AddParameter("$text", element.Text);
            command.AddParameter("$start", element.StartLine);
            command.AddParameter("$end", element.EndLine);
            command.AddParameter("$sourceStart", element.SourceStart);
            command.AddParameter("$sourceLength", element.SourceLength);
            command.AddParameter("$selfHash", element.SelfHash);
            command.AddParameter("$subtreeHash", element.SubtreeHash);
            command.AddParameter("$heading", element.HeadingPath);
            command.AddParameter("$ord", index);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        for (var index = 0; index < chunks.Count; index++)
        {
            var chunk = chunks[index];
            var vector = config.Embedding.Enabled ? vectors[index] : null;
            var insertChunk = db.CreateCommand();
            insertChunk.Transaction = transaction;
            insertChunk.CommandText = "insert into chunks(document_id,path,pointer,text,heading_path,embedding_text_hash,embedding_model,embedding_dimensions) values($doc,$path,$ptr,$text,$heading,$hash,$model,$dim); select last_insert_rowid();";
            insertChunk.AddParameter("$doc", documentId);
            insertChunk.AddParameter("$path", chunk.Path);
            insertChunk.AddParameter("$ptr", chunk.StartPointer.Value);
            insertChunk.AddParameter("$text", chunk.Text);
            insertChunk.AddParameter("$heading", chunk.HeadingPath);
            insertChunk.AddParameter("$hash", config.Embedding.Enabled ? chunk.EmbeddingTextHash : null);
            insertChunk.AddParameter("$model", config.Embedding.Enabled ? config.Embedding.EffectiveModel : null);
            insertChunk.AddParameter("$dim", vector?.Values.Length);
            var chunkId = (long)(await insertChunk.ExecuteScalarAsync(cancellationToken))!;

            var fts = db.CreateCommand();
            fts.Transaction = transaction;
            fts.CommandText = "insert into chunks_fts(rowid, text, heading_path) values($id, $text, $heading)";
            fts.AddParameter("$id", chunkId);
            fts.AddParameter("$text", chunk.Text);
            fts.AddParameter("$heading", chunk.HeadingPath ?? "");
            await fts.ExecuteNonQueryAsync(cancellationToken);

            if (vector is not null)
            {
                var vectorCommand = db.CreateCommand();
                vectorCommand.Transaction = transaction;
                vectorCommand.CommandText = "insert into chunk_vectors(rowid, embedding) values($id, $embedding)";
                vectorCommand.AddParameter("$id", chunkId);
                vectorCommand.AddParameter("$embedding", SqliteVectorSerializer.ToJson(vector.Values));
                await vectorCommand.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> DeleteMissingDocumentsAsync(
        IReadOnlySet<string> currentRelativePaths,
        CancellationToken cancellationToken)
    {
        await using var db = factory.Open();
        if (config.Embedding.Enabled) SqliteVectorExtensionLoader.Load(db);
        var documents = new List<(long Id, string Path)>();
        var command = db.CreateCommand();
        command.CommandText = "select id, path from documents";
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                documents.Add((reader.GetInt64(0), reader.GetString(1)));
            }
        }

        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken);
        var deleted = 0;
        foreach (var document in documents.Where(document => !currentRelativePaths.Contains(document.Path)))
        {
            await deletionService.DeleteDocumentByIdAsync(db, document.Id, cancellationToken, transaction);
            deleted++;
        }

        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }

    public async Task<bool> DeleteDocumentAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        await using var db = factory.Open();
        if (config.Embedding.Enabled) SqliteVectorExtensionLoader.Load(db);
        var documentId = await db.ScalarLongAsync(
            "select id from documents where path = $path",
            [("$path", relativePath)],
            cancellationToken);
        if (documentId is null) return false;

        await using var transaction = (SqliteTransaction)await db.BeginTransactionAsync(cancellationToken);
        await deletionService.DeleteDocumentByIdAsync(db, documentId.Value, cancellationToken, transaction);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
