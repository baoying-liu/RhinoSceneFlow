#if WINDOWS
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
#endif
using System.Text.Json;
using RhinoSceneFlow.Core;

if(args.Length!=1)throw new ArgumentException("Expected a texture bake request JSON file.");
var request=JsonSerializer.Deserialize<TextureBakeRequest>(File.ReadAllText(args[0]),MaterialLibrary.Json)??throw new InvalidDataException("Missing texture bake request.");
request.Settings.Validate();
if(request.Version!=1||request.Key.Length!=64||request.Key.Any(c=>!Uri.IsHexDigit(c))||!Path.IsPathFullyQualified(request.OutputDirectory)||!request.Maps.ContainsKey("baseColor")||request.Maps.Keys.Any(k=>!MaterialLibrary.Slots.Contains(k)))throw new InvalidDataException("Invalid texture bake request.");
var sampler=new RandomTextureSampler(request.Settings,request.Seed,request.WidthMeters,request.HeightMeters);
string target=Path.GetFullPath(request.OutputDirectory),parent=Path.GetDirectoryName(target)!;Directory.CreateDirectory(parent);
// Cache leases are independent of the short metadata transaction lock.
FileStream? lease=null;var clock=System.Diagnostics.Stopwatch.StartNew();
while(lease==null){try{lease=new FileStream(target+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}catch(IOException){if(clock.Elapsed.TotalMinutes>10)throw;await Task.Delay(100);}}
using(lease)
{
    if(File.Exists(Path.Combine(target,"manifest.json"))){Console.WriteLine("Cached");return;}
    if(Directory.Exists(target))throw new InvalidDataException("Random texture cache is incomplete; choose a new seed to create a new cache.");
    string staging=Path.Combine(parent,".staging-"+Guid.NewGuid().ToString("N")[..16]);Directory.CreateDirectory(staging);
    try
    {
        var manifest=new TextureBakeManifest{Key=request.Key,WidthMeters=request.WidthMeters*sampler.Span,HeightMeters=request.HeightMeters*sampler.Span};int mapIndex=0;
        foreach(var (slot,path) in request.Maps)
        {
            if(!request.Sha256.TryGetValue(slot,out var hash)||RandomImage.Hash(path)!=hash)throw new InvalidDataException("Source image changed: "+slot);
            var image=ReadTexture(path,slot,sampler.Span);
            string name=request.Key[..24]+"_"+slot+".png",destination=Path.Combine(staging,name);
            using(var stream=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                WriteTexture(stream,image,sampler,slot,(count,height)=>Console.WriteLine($"PROGRESS {mapIndex} {count} {height} {request.Maps.Count}"));
                stream.Flush(true);
            }
            manifest.Maps[slot]=name;manifest.Sha256[slot]=RandomImage.Hash(destination);
            mapIndex++;Console.WriteLine($"MAP {mapIndex}/{request.Maps.Count}");
        }
        using(var file=new FileStream(Path.Combine(staging,"manifest.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] data=System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest,MaterialLibrary.Json));file.Write(data);file.Flush(true);}
        var publish=System.Diagnostics.Stopwatch.StartNew();
        while(true){try{Directory.Move(staging,target);break;}catch(IOException) when(publish.Elapsed.TotalSeconds<2){await Task.Delay(40);}}
        Console.WriteLine("Completed");
    }
    finally
    {
        // This is the unique staging directory created above, under the explicitly
        // requested cache parent. Never remove a published cache used by Rhino.
        if(!Path.GetFullPath(staging).StartsWith(parent+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected cache staging path.");
        if(Directory.Exists(staging))Directory.Delete(staging,true);
    }
}

static RandomImage ReadTexture(string path,string slot,int span)
{
    const string sizeError="Random texture exceeds 8192 pixels. Reduce the repeat span; source detail is never silently downsampled.";
    bool requireOpaque=slot=="baseColor";
#if WINDOWS
    using var original=new Bitmap(path);int width=original.Width,height=original.Height;
    if(width>8192/span||height>8192/span)throw new InvalidDataException(sizeError);
    using var source=new Bitmap(width,height,PixelFormat.Format32bppArgb);
    using(var graphics=Graphics.FromImage(source))graphics.DrawImageUnscaled(original,0,0);
    var bits=source.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
    var rgb=new byte[checked(width*height*3)];var row=new byte[width*4];
    try
    {
        for(int y=0;y<height;y++)
        {
            Marshal.Copy(bits.Scan0+y*bits.Stride,row,0,row.Length);
            CopyColor(row,rgb.AsSpan(y*width*3,width*3),requireOpaque,2);
        }
    }
    finally{source.UnlockBits(bits);}
#else
    var source=RasterFile.Read(path,8192/span,sizeError);
    int width=source.Width,height=source.Height;
    var rgb=new byte[checked(width*height*3)];
    CopyColor(source.Pixels,rgb,requireOpaque,0);
#endif
    return new RandomImage(width,height,rgb);
}

static void CopyColor(ReadOnlySpan<byte> source,Span<byte> rgb,bool requireOpaque,int redIndex)
{
    for(int from=0,to=0;from<source.Length;from+=4,to+=3)
    {
        if(requireOpaque&&source[from+3]!=255)throw new InvalidDataException("Randomization currently requires opaque base color.");
        rgb[to]=source[from+redIndex];
        rgb[to+1]=source[from+1];
        rgb[to+2]=source[from+2-redIndex];
    }
}

static void WriteTexture(Stream stream,RandomImage image,RandomTextureSampler sampler,string slot,Action<int,int> progress)
{
    int width=image.Width*sampler.Span,height=image.Height*sampler.Span;
    bool color=slot=="baseColor";
    int completedRows=0,checkpoint=Math.Max(1,height/20);
    var options=new ParallelOptions{MaxDegreeOfParallelism=Math.Min(8,Environment.ProcessorCount)};
#if WINDOWS
    using var output=new Bitmap(width,height,PixelFormat.Format24bppRgb);
    var bits=output.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
    try
    {
        Parallel.For(0,height,options,y=>
        {
            var row=new byte[Math.Abs(bits.Stride)];
            BakeRow(row,y,2);
            Marshal.Copy(row,0,bits.Scan0+y*bits.Stride,row.Length);
            ReportRow();
        });
    }
    finally{output.UnlockBits(bits);}
    output.Save(stream,ImageFormat.Png);
#else
    int stride=width*3;
    var output=new byte[checked(stride*height)];
    Parallel.For(0,height,options,y=>
    {
        BakeRow(output.AsSpan(y*stride,stride),y,0);
        ReportRow();
    });
    RasterFile.WritePng(stream,width,height,output,alpha:false);
#endif

    void BakeRow(Span<byte> row,int y,int redIndex)
    {
        for(int x=0;x<width;x++)
        {
            var sample=sampler.Sample(image,(x+.5)/image.Width,1-(y+.5)/image.Height,slot);
            row[x*3+redIndex]=RandomImage.Encode(sample.R,color);
            row[x*3+1]=RandomImage.Encode(sample.G,color);
            row[x*3+2-redIndex]=RandomImage.Encode(sample.B,color);
        }
    }

    void ReportRow()
    {
        int count=Interlocked.Increment(ref completedRows);
        if(count%checkpoint==0||count==height)progress(count,height);
    }
}
