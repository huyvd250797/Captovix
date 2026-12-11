using System.IO;
namespace Captovix;
internal static class VideoSourceProtection
{
    internal static HashSet<string> Referenced(string root,IEnumerable<string> excludedProjectIds)
    {
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var excluded=excludedProjectIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folder=Path.Combine(root,"VideoProjects");if(!Directory.Exists(folder))return result;
        var projects=Directory.EnumerateFiles(folder,"*.cvxvideo*").Where(p=>p.EndsWith(".cvxvideo",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".cvxvideo.bak",StringComparison.OrdinalIgnoreCase)).Select(p=>p.EndsWith(".bak",StringComparison.OrdinalIgnoreCase)?p[..^4]:p).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach(var path in projects){if(excluded.Contains(Path.GetFileNameWithoutExtension(path)))continue;
            VideoProject? project=null;try{project=VideoProject.Open(path);}catch{if(File.Exists(path+".bak"))project=VideoProject.Open(path+".bak");else throw;}
            if(project==null)throw new InvalidDataException("Không đọc được dự án video: "+path);
            foreach(var input in project.Inputs){Add(input.Path);foreach(var file in RecordingAudioFiles.Existing(input.Path))Add(file);Add(RecordingPresenter.PathFor(input.Path));Add(RecordingCamera.PathFor(input.Path));Add(RecordingCamera.MetadataFor(input.Path));}
            foreach(var camera in project.Cameras.Values)Add(camera.Path);
            foreach(var audio in project.AudioTracks)if(audio.File is {} file)Add(file);
        }
        return result;
        void Add(string path)=>result.Add(Path.GetFullPath(path));
    }
}
