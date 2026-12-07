using System.Diagnostics;
using Unite.Analysis.Configuration.Options;
using Unite.Analysis.Helpers;
using Unite.Analysis.Models;
using Unite.Analysis.Models.Enums;
using Unite.Data.Entities.Omics.Analysis.Enums;

namespace Unite.Analysis.Services.Scell;

public class AnalysisService : AnalysisService<Models.Criteria.Analysis>
{
    private readonly ContextLoader _contextLoader;

    public static readonly string SamplesDirectoryName = InputFile("samples");
    public static readonly string AnnotationsFileName = InputFile("annotations.tsv");
    public static readonly string ResultMetaFileName = OutputFile("result.meta.json");
    public override string DefaultLoadFileName => ResultMetaFileName;


    public AnalysisService(IAnalysisOptions options, ContextLoader contextLoader) : base(options)
    {
        _contextLoader = contextLoader;
    }


    public override async Task<AnalysisTaskResult> Prepare(Models.Criteria.Analysis model, params object[] args)
    {
        var stopwatch = Stopwatch.StartNew();

        var directoryPath = GetWorkingDirectoryPath(model.Id);
        var inputDirectoryPath = Path.Combine(directoryPath, InputDirectoryName);
        var samplesDirectoryPath = DirectoryManager.EnsureCreated(directoryPath, SamplesDirectoryName);

        var context = await _contextLoader.LoadDatasetData(model.Datasets.SingleOrDefault(), [AnalysisType.RNASeqSc, AnalysisType.RNASeqSn]);

        await DataLoader.DownloadResources(context, samplesDirectoryPath, args[0].ToString(), _options.DataHost);

        await MetaLoader.PrepareMetadata(context, inputDirectoryPath);

        if (!string.IsNullOrWhiteSpace(model.Annotations))
        {
            model.Options.Meta = true;
            
            File.WriteAllText(Path.Combine(directoryPath, AnnotationsFileName), model.Annotations);
        }

        MemberJsonSerializer.Serialize(Path.Combine(directoryPath, OptionsFileName), model.Options);

        stopwatch.Stop();

        return AnalysisTaskResult.Success(stopwatch.Elapsed.TotalSeconds);
    }

    public async override Task<AnalysisTaskResult> Process(string key, params object[] args)
    {
        var path = GetWorkingDirectoryPath(key);

        var url = $"{_options.ScellUrl}/api/run?key={key}";

        var analysisResult = await ProcessRemotely(url);

        if (analysisResult.Status == AnalysisTaskStatus.Success)
        {
            DirectoryManager.Delete(Path.Combine(path, SamplesDirectoryName));
            
            ArchiveResults(path);
        }

        return analysisResult;
    }

    public async override Task<Stream> Load(string key, params object[] args)
    {
        var path = Path.Combine(GetWorkingDirectoryPath(key), ResultMetaFileName);

        var stream = File.OpenRead(path);

        return await Task.FromResult(stream);
    }

    public override Task Delete(string key, params object[] args)
    {
        var directoryPath = Path.Combine(_options.DataPath, key);

        if (Directory.Exists(directoryPath))
        {
            Directory.Delete(directoryPath, true);
        }

        return Task.CompletedTask;
    }
}
