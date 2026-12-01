#:property PublishAot=false
#:property RestorePackagesWithLockFile=false

using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using var package = ZipFile.OpenRead(args[0]);
using var symbols = ZipFile.OpenRead(args[1]);
foreach (var framework in args.Skip(2))
{
    string prefix = $"lib/{framework}/KeelMatrix.RData";
    using var assembly = OpenPart(package, prefix + ".dll");
    using var pe = new PEReader(assembly);
    var entry = pe.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.CodeView);
    var codeView = pe.ReadCodeViewDebugDirectoryData(entry);
    using var pdb = OpenPart(symbols, prefix + ".pdb");
    using var provider = MetadataReaderProvider.FromPortablePdbStream(pdb);
    var id = new BlobContentId(provider.GetMetadataReader().DebugMetadataHeader!.Id);
    if (codeView.Age != 1 || codeView.Guid != id.Guid || entry.Stamp != id.Stamp)
    {
        Console.Error.WriteLine($"Portable PDB does not match the {framework} library.");
        return 1;
    }
}

return 0;

static MemoryStream OpenPart(ZipArchive archive, string name)
{
    using var entry = archive.GetEntry(name)!.Open();
    var data = new MemoryStream();
    entry.CopyTo(data);
    data.Position = 0;
    return data;
}
