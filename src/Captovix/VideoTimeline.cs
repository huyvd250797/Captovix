namespace Captovix;

internal sealed class VideoTimeline(VideoProject project)
{
    private readonly List<VideoProject> _undo=[];
    private readonly List<VideoProject> _redo=[];
    internal VideoProject Project {get;private set;}=project.Upgrade();
    internal bool CanUndo=>_undo.Count>0;
    internal bool CanRedo=>_redo.Count>0;
    internal VideoRange Selected=>Project.Clips[Project.SelectedClip];

    internal (int Index,TimeSpan SourcePosition) Map(TimeSpan position)
    {
        var clips=Project.Clips;
        TimeSpan offset=TimeSpan.Zero;
        for(int i=0;i<clips.Length;i++){
            var clip=clips[i];
            if(position<offset+clip.Duration||i==clips.Length-1)
                return (i,clip.SourceAt(position-offset));
            offset+=clip.Duration;
        }
        throw new InvalidOperationException();
    }

    internal TimeSpan Offset(int index)
    {
        long ticks=0;
        for(int i=0;i<index;i++)ticks+=Project.Clips[i].Duration.Ticks;
        return TimeSpan.FromTicks(ticks);
    }

    internal void Seek(TimeSpan position)
    {
        position=Clamp(position,TimeSpan.Zero,Project.Duration);
        Project=Project with{Position=position,SelectedClip=Map(position).Index};
    }

    internal void Track(int index,TimeSpan sourcePosition)
    {
        var clip=Project.Clips[index];
        var position=Offset(index)+clip.LocalAt(sourcePosition);
        Project=Project with{Position=position,SelectedClip=index};
    }

    internal bool Split(TimeSpan minimum)
    {
        var (index,sourcePosition)=Map(Project.Position);
        if(Project.Clips.Length>=VideoProject.MaximumClips||
            !Project.Clips[index].TrySplit(sourcePosition,minimum,out var left,out var right))return false;
        if(Project.NextClipNumber==int.MaxValue)return false;
        right=right with{Number=Project.NextClipNumber};
        Change([..Project.Clips.Take(index),left,right,..Project.Clips.Skip(index+1)],index+1,Project.Position,
            Project with{NextClipNumber=Project.NextClipNumber+1});
        return true;
    }

    internal bool Trim(bool start,TimeSpan minimum)
    {
        int index=Project.SelectedClip;
        var clip=Project.Clips[index];
        var source=clip.SourceAt(Project.Position-Offset(index));
        var updated=start?clip with{Start=source}:clip with{End=source};
        if(updated==clip||updated.SourceDuration<=TimeSpan.Zero||updated.MovingDuration<minimum)return false;
        if(clip.Motion!=null){
            double fraction=(source-clip.Start).TotalSeconds/clip.SourceDuration.TotalSeconds;
            updated=updated with{Motion=clip.Timing.Slice(start?fraction:0,start?1:fraction,true,true,true)};
        }
        var clips=(VideoRange[])Project.Clips.Clone();
        clips[index]=updated;
        Change(clips,index,start?Offset(index):Project.Position);
        return true;
    }

    internal bool TrimRange(TimeSpan from,TimeSpan to,TimeSpan minimum){
        int index=Project.SelectedClip;var clip=Selected;
        if(from<clip.Start||to>clip.End||to<=from||clip.Timing.Playback(to-from)<minimum||from==clip.Start&&to==clip.End)return false;
        var updated=clip with{Start=from,End=to};
        if(clip.Motion!=null)updated=updated with{Motion=clip.Timing.Slice((from-clip.Start).TotalSeconds/clip.SourceDuration.TotalSeconds,(to-clip.Start).TotalSeconds/clip.SourceDuration.TotalSeconds,to==clip.End,from==clip.Start,to==clip.End)};
        var clips=(VideoRange[])Project.Clips.Clone();clips[index]=updated;Change(clips,index,Offset(index));return true;
    }

    // Append a copy rather than shifting absolute-time layers and music.
    internal bool Duplicate()
    {
        var p=Project;var clip=Selected;
        if(p.Clips.Length>=VideoProject.MaximumClips||p.NextClipNumber==int.MaxValue||
            p.Duration+clip.Duration>TimeSpan.FromDays(30))return false;
        var start=Offset(p.SelectedClip);var end=start+clip.Duration;
        var copied=p.Tracks.Select(t=>t.Slice(start,end)).OfType<VideoMarkTrack>()
            .Select(t=>t with{Id=Guid.NewGuid(),Start=t.Start+p.Duration,End=t.End+p.Duration}).ToArray();
        if(p.Tracks.Length+copied.Length>VideoProject.MaximumTracks||!VideoStudioRules.WithinImageBudget(p.Tracks.Concat(copied)))return false;
        Change([..p.Clips,clip with{Number=p.NextClipNumber}],p.Clips.Length,p.Duration,
            p with{NextClipNumber=p.NextClipNumber+1,Tracks=[..p.Tracks,..copied]});
        return true;
    }

    internal bool AppendTracks(VideoMarkTrack[] tracks)
    {
        if(tracks.Length==0||Project.Tracks.Length+tracks.Length>VideoProject.MaximumTracks||!VideoStudioRules.WithinImageBudget(Project.Tracks.Concat(tracks))||
            tracks.Any(t=>t.Id==Guid.Empty||t.Start<TimeSpan.Zero||t.End>Project.Duration||t.End<=t.Start||!t.Mark.IsValid())||
            Project.Tracks.Concat(tracks).Select(t=>t.Id).Distinct().Count()!=Project.Tracks.Length+tracks.Length)return false;
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Tracks=[..Project.Tracks,..tracks]});
        return true;
    }

    internal bool Delete()
    {
        if(Project.Clips.Length<=1)return false;
        int index=Project.SelectedClip;
        var clips=Project.Clips.Where((_,i)=>i!=index).ToArray();
        int selected=Math.Min(index,clips.Length-1);
        Change(clips,selected,Offset(selected));
        return true;
    }

    internal bool Move(int from,int insertion)
    {
        var clips=Project.Clips.ToList();
        if(from<0||from>=clips.Count||insertion<0||insertion>clips.Count)return false;
        int target=insertion>from?insertion-1:insertion;
        if(target==from)return false;
        var clip=clips[from];
        var local=Project.SelectedClip==from?Project.Position-Offset(from):TimeSpan.Zero;
        clips.RemoveAt(from);
        clips.Insert(target,clip);
        var offset=TimeSpan.FromTicks(clips.Take(target).Sum(item=>item.Duration.Ticks));
        Change([..clips],target,offset+local);
        return true;
    }

    internal bool Append(VideoInput input)
    {
        if(Project.NextClipNumber==int.MaxValue||Project.Clips.Length>=VideoProject.MaximumClips||Project.Duration+input.Duration>TimeSpan.FromDays(30))return false;
        input.Validate();
        var project=Project;
        int index=Array.FindIndex(project.Inputs.ToArray(),existing=>existing==input);
        if(index<0){
            index=project.AdditionalSources.Length+1;
            project=project with{AdditionalSources=[..project.AdditionalSources,input]};
        }
        Change([..project.Clips,new VideoRange(TimeSpan.Zero,input.Duration){SourceIndex=index,Number=project.NextClipNumber}],
            project.Clips.Length,project.Duration,project with{NextClipNumber=project.NextClipNumber+1});
        return true;
    }

    internal bool SetMotion(VideoMotion motion)
    {
        if(!motion.IsValid()||motion==Selected.Timing)return false;
        int index=Project.SelectedClip;
        var clip=Selected;
        var updated=clip with{Motion=motion};
        if(updated.MovingDuration<=TimeSpan.Zero||Project.Duration-clip.Duration+updated.Duration>TimeSpan.FromDays(30))return false;
        var offset=Offset(index);
        var local=Project.Position-offset;
        var next=local>=clip.MovingDuration?updated.MovingDuration+local-clip.MovingDuration:updated.LocalAt(clip.SourceAt(local));
        var clips=(VideoRange[])Project.Clips.Clone();
        clips[index]=updated;
        Change(clips,index,offset+next);
        return true;
    }

    internal bool SetCanvas(VideoCanvasLayout canvas,VideoClipLayout layout)
    {
        if(!canvas.IsValid()||!layout.IsValid())return false;
        var clips=(VideoRange[])Project.Clips.Clone();
        var clipLayout=layout==VideoClipLayout.Default?null:layout;
        if(canvas==Project.Canvas&&Selected.Layout==clipLayout)return false;
        clips[Project.SelectedClip]=Selected with{Layout=clipLayout};
        Change(clips,Project.SelectedClip,Project.Position,Project with{Canvas=canvas});
        return true;
    }

    internal bool SetTrack(VideoMarkTrack track)
    {
        if(track.Id==Guid.Empty||!track.ValidState()||!track.Mark.IsValid()||track.Start<TimeSpan.Zero
            ||track.End>Project.Duration||track.End<=track.Start)return false;
        int index=Array.FindIndex(Project.Tracks,item=>item.Id==track.Id);
        if(index<0&&Project.Tracks.Length>=VideoProject.MaximumTracks)return false;
        if(index>=0&&(Project.Tracks[index].Locked||Project.Tracks[index]==track))return false;
        var tracks=index<0?[..Project.Tracks,track]:(VideoMarkTrack[])Project.Tracks.Clone();
        if(index>=0)tracks[index]=track;
        if(!VideoStudioRules.WithinImageBudget(tracks))return false;
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Tracks=tracks});
        return true;
    }

    internal bool RemoveTrack(Guid id)
    {
        if(Project.Tracks.Any(track=>track.Id==id&&track.Locked))return false;
        var tracks=Project.Tracks.Where(track=>track.Id!=id).ToArray();
        if(tracks.Length==Project.Tracks.Length)return false;
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Tracks=tracks});
        return true;
    }

    internal bool SetTrackState(Guid id,bool visible,bool locked)
    {
        int index=Array.FindIndex(Project.Tracks,t=>t.Id==id);
        if(index<0||Project.Tracks[index].Visible==visible&&Project.Tracks[index].Locked==locked)return false;
        var tracks=(VideoMarkTrack[])Project.Tracks.Clone();tracks[index]=tracks[index] with{Visible=visible,Locked=locked};
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Tracks=tracks});return true;
    }
    internal bool MoveTrack(Guid id,int delta)
    {
        var tracks=Project.Tracks.ToList();int from=tracks.FindIndex(t=>t.Id==id);int to=from+delta;
        if(from<0||to<0||to>=tracks.Count||tracks[from].Locked)return false;
        var item=tracks[from];tracks.RemoveAt(from);tracks.Insert(to,item);
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Tracks=[..tracks]});return true;
    }
    internal bool SetTransition(string kind,double seconds)
    {
        var clips=(VideoRange[])Project.Clips.Clone();var value=Selected with{Transition=kind,TransitionSeconds=seconds};
        if(!VideoStudioRules.ValidTransition(value)||value==Selected)return false;
        clips[Project.SelectedClip]=value;Change(clips,Project.SelectedClip,Project.Position);return true;
    }
    internal bool SetCamera(int source,VideoCamera? camera)
    {
        if(source<0||source>Project.AdditionalSources.Length||camera?.IsValid()==false)return false;
        if(Project.Cameras.GetValueOrDefault(source)==camera)return false;
        var cameras=new Dictionary<int,VideoCamera>(Project.Cameras);
        if(camera==null)cameras.Remove(source);
        else cameras[source]=camera;
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Cameras=cameras});
        return true;
    }

    internal bool SetCues(VideoCue[] cues,bool visible)
    {
        if(cues.Length>22000||cues.Any(cue=>!cue.IsValid(Project.AdditionalSources.Length+1)
            ||cue.At>=Project.Input(cue.SourceIndex).Duration))return false;
        if(visible==Project.ShowCues&&Project.Cues.SequenceEqual(cues))return false;
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{Cues=cues,ShowCues=visible});
        return true;
    }

    internal bool SetAudio(VideoAudioTrack track)
    {
        if(!track.IsValid())return false;
        var current=VideoAudioPlan.Settings(Project,track.Lane);
        if(track==current)return false;
        var tracks=Project.AudioTracks.Where(item=>item.Lane!=track.Lane).ToList();
        if(track.Volume!=100||track.Muted||track.Solo||track.FadeIn!=TimeSpan.Zero||track.FadeOut!=TimeSpan.Zero
            ||track.File!=null||track.Cuts.Length>0)tracks.Add(track);
        Change(Project.Clips,Project.SelectedClip,Project.Position,Project with{AudioTracks=[..tracks]});
        return true;
    }

    internal bool Undo()=>Restore(_undo,_redo);
    internal bool Redo()=>Restore(_redo,_undo);

    private bool Restore(List<VideoProject> source,List<VideoProject> destination)
    {
        if(source.Count==0)return false;
        destination.Add(Project);
        Project=source[^1];
        source.RemoveAt(source.Count-1);
        return true;
    }

    private void Change(VideoRange[] clips,int selection,TimeSpan position,VideoProject? source=null)
    {
        if(_undo.Count>=100)_undo.RemoveAt(0);
        _undo.Add(Project);
        _redo.Clear();
        Project=(source??Project) with{Version=VideoProject.CurrentVersion,Clips=clips,SelectedClip=selection};
        var duration=Project.Duration;
        var selectedStart=Offset(selection);
        var tracks=Project.Tracks;
        if(tracks.Any(track=>track.End>duration))
            tracks=tracks.Select(track=>track.Slice(TimeSpan.Zero,duration)).OfType<VideoMarkTrack>().ToArray();
        Project=Project with{Position=Clamp(position,selectedStart,selectedStart+clips[selection].Duration),Tracks=tracks};
    }

    private static TimeSpan Clamp(TimeSpan value,TimeSpan min,TimeSpan max)=>value<min?min:value>max?max:value;
}
