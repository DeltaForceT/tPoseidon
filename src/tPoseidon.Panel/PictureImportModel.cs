using System.Collections.Concurrent;
using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Import;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public interface IPictureBackend
{
    ImportedPictureCatalog Catalog();

    Task<PictureProfile> ProfileAsync(PictureKind kind, IReadOnlyList<PictureRef> references);

    ImportedPicture Import(PictureKind kind, string label, PictureFitResult fit);

    PictureDeployResult Deploy();

    ImportedPicture AddFile(PictureKind kind, string label, byte[] file, int width, int height, int bits);
}

public sealed class PictureBackend(Func<string> serverFolder, Func<string> clientFolder) : IPictureBackend
{
    private readonly ConcurrentDictionary<(PictureKind Kind, string Client), PictureProfile> _profiles = new();

    public ImportedPictureCatalog Catalog() => ImportedPictureCatalog.Load(serverFolder());

    public Task<PictureProfile> ProfileAsync(PictureKind kind, IReadOnlyList<PictureRef> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        var client = clientFolder();
        if (_profiles.TryGetValue((kind, client), out var known))
        {
            return Task.FromResult(known);
        }

        return Task.Run(() =>
        {
            var profile = PictureProfiler.Measure(kind, client, references.Where(item => !FashionFiles.IsCustom(item.File)));
            if (profile.IsMeasured)
            {
                _profiles[(kind, client)] = profile;
            }

            return profile;
        });
    }

    public ImportedPicture Import(PictureKind kind, string label, PictureFitResult fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return AddFile(kind, label, PictureFile.Build(fit), fit.Picture!.Width, fit.Picture.Height, fit.Bits);
    }

    public ImportedPicture AddFile(PictureKind kind, string label, byte[] file, int width, int height, int bits)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(file);
        var catalog = Catalog();
        var picture = catalog.Add(kind, label, file, width, height, bits);
        if (HasClient())
        {
            catalog.Deploy(clientFolder());
        }

        CatalogHub.Notify(CatalogSources.GameData);
        return picture;
    }

    public PictureDeployResult Deploy() => HasClient() ? Catalog().Deploy(clientFolder()) : PictureDeployResult.Empty;

    private bool HasClient() => clientFolder() is { Length: > 0 } folder && Directory.Exists(folder);
}

public sealed class PictureImportModel
{
    private readonly IPictureBackend _backend;
    private readonly Func<IReadOnlyList<PictureRef>> _references;
    private int _sizeIndex;
    private bool _otherBits;
    private bool _enlarge = true;
    private ClientPicture? _source;

    public PictureImportModel(IPictureBackend backend, PictureKind kind, Func<IReadOnlyList<PictureRef>> references)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _references = references ?? throw new ArgumentNullException(nameof(references));
        Kind = kind;
    }

    public event Action? Changed;

    public PictureKind Kind { get; }

    public PictureProfile? Profile { get; private set; }

    public bool Measuring { get; private set; }

    public string SourceName { get; private set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string Problem { get; private set; } = string.Empty;

    public PictureFitResult? Fit { get; private set; }

    public ClientPicture? Source => _source;

    public bool CanImport => Fit is { Ready: true };

    public int SizeIndex
    {
        get => _sizeIndex;
        set
        {
            _sizeIndex = value;
            Refit();
        }
    }

    public bool OtherBits
    {
        get => _otherBits;
        set
        {
            _otherBits = value;
            Refit();
        }
    }

    public bool Enlarge
    {
        get => _enlarge;
        set
        {
            _enlarge = value;
            Refit();
        }
    }

    public IReadOnlyList<string> NoteLines => Fit is null ? [] : [.. Fit.Notes.Select(Describe)];

    public IReadOnlyList<ImportedPicture> Imported => [.. _backend.Catalog().Of(Kind)];

    public async Task PrepareAsync()
    {
        Measuring = true;
        Raise();
        try
        {
            Profile = await _backend.ProfileAsync(Kind, _references()).ConfigureAwait(true);
        }
        finally
        {
            Measuring = false;
        }

        Refit();
    }

    public bool LoadPng(Stream png, string name)
    {
        ArgumentNullException.ThrowIfNull(png);
        Problem = string.Empty;
        try
        {
            _source = FashionPictures.Read(png);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or NotSupportedException or IOException)
        {
            _source = null;
            Fit = null;
            Problem = Loc.T(Str.PictureImportNotPicture);
            Raise();
            return false;
        }

        SourceName = name;
        if (Label.Length == 0)
        {
            Label = Path.GetFileNameWithoutExtension(name);
        }

        Refit();
        return true;
    }

    public ImportedPicture? Commit()
    {
        if (Fit is not { Ready: true } fit)
        {
            return null;
        }

        var label = Label.Trim().Length == 0 ? Path.GetFileNameWithoutExtension(SourceName) : Label.Trim();
        var picture = _backend.Import(Kind, label, fit);
        Reset();
        return picture;
    }

    public void Reset()
    {
        _source = null;
        Fit = null;
        SourceName = string.Empty;
        Label = string.Empty;
        Problem = string.Empty;
        Raise();
    }

    public static string Describe(PictureNoteLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Note switch
        {
            PictureNote.NotMeasured => Loc.T(Str.PictureImportNoteNotMeasured),
            PictureNote.Empty => Loc.T(Str.PictureImportNoteEmpty),
            PictureNote.TooLarge => Loc.T(Str.PictureImportNoteTooLarge),
            PictureNote.Trimmed => Loc.F(Str.PictureImportNoteTrimmed, Number(line.First), Number(line.Second), Number(line.Third), Number(line.Fourth)),
            PictureNote.Shrunk => Loc.F(Str.PictureImportNoteShrunk, Number(line.First), Number(line.Second), Number(line.Third), Number(line.Fourth)),
            PictureNote.Enlarged => Loc.F(Str.PictureImportNoteEnlarged, Number(line.First), Number(line.Second), Number(line.Third), Number(line.Fourth)),
            PictureNote.SemiTransparent => Loc.F(Str.PictureImportNoteSemi, Number(line.First)),
            _ => Loc.T(Str.PictureImportNoteColours16),
        };
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private void Refit()
    {
        Fit = _source is null || Profile is null ? null : PictureFit.Fit(_source, Profile, new PictureFitOptions { SizeIndex = _sizeIndex, OtherBits = _otherBits, Enlarge = _enlarge });
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}
