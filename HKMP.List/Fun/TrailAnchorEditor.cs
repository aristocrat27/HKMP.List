using System;
using System.Linq;
using HKMP.List.Client;
using HKMP.List.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using F = HKMP.List.UI.ListUiFactory;

namespace HKMP.List.UI;

public sealed partial class ListUiController
{
    private string _trailClip;
    private bool _trailPaused;
    private int _trailFrame;

    private Action<Color> TrailAnchorEditor(TrailStyle style)
    {
        Caption(T("Trail origin"),true);
        var me=_state?.GetPlayers().FirstOrDefault(IsLocalPlayerRow);
        byte id=me!=null ? GetDisplayedSkinId(me) :
            Pref.HasListSkinOverride ? Pref.ListSkinOverrideId : Pref.PreferredSkinId;
        var idle=ListSkinPreviewProvider.GetReferenceDefinition(_addon.Api,ListSkinPreviewMode.Side);
        var atlas=ListSkinPreviewProvider.GetSkinTexture(_addon.Api,id);
        if (!atlas && id!=0) atlas=ListSkinPreviewProvider.GetSkinTexture(null,id);
        if (!atlas)
        {
            Caption(T("Load a save to position the trail."));
            return null;
        }
        var player=ListSkinPreviewProvider.FindReferencePlayer(_addon.Api);
        var animator=player ? player.GetComponent<tk2dSpriteAnimator>() : null;
        var clips=PreviewClips(animator);
        bool animate=idle?.uvs?.Length==4 && clips.Length>0;
        Caption(animate ? T("Place the marker in the starting pose. Open the animation list with the arrow.") :
            T("Drag the marker to set the origin. Load a save to preview animations."));
        float controlsTop=_height;
        if (animate) _height+=44;
        const float height=332;
        float width=_body.rect.width-6;
        float scale=Mathf.Min(height-16,width-16)/4;
        var field=F.CreateImage(_body,"TrailOrigin",Chrome.Panel,true);
        Chrome.Round(field);
        Box(field,3,_height,width,height);
        field.gameObject.AddComponent<RectMask2D>();
        var label=F.CreateText(field.transform,"Skin",T("Skin")+" #"+id,14,Subtle);
        Box(label,14,6,125,26);

        var portrait=F.CreateObject(field.transform,"Pose").AddComponent<TrailPortrait>();
        portrait.texture=atlas;
        bool hasFrame=idle?.uvs?.Length==4;
        portrait.Uv=hasFrame ? idle.uvs : TrailPortrait.MenuFrame;
        portrait.raycastTarget=false;
        var size=hasFrame ? (Vector2)idle.GetBounds().size : new Vector2(61,130)/64f;
        F.SetCentered(portrait.rectTransform,size*scale,Vector2.zero);

        var sample=F.CreateObject(field.transform,"Sample").AddComponent<TrailSample>();
        sample.raycastTarget=false;
        sample.color=FunRuntime.Tint(style.Rgb);
        sample.Roundness=style.Roundness;
        float diameter=style.Width*.01f*scale;
        var start=TrailAnchor.Offset(style)*scale;
        F.SetCentered(sample.rectTransform,new Vector2(Mathf.Min(width*.4f,scale*(.65f+style.Length*.012f)),diameter),start);
        sample.rectTransform.pivot=new Vector2(0,.5f);
        if (style.Behind) sample.transform.SetSiblingIndex(portrait.transform.GetSiblingIndex());

        var marker=F.CreateObject(field.transform,"Origin").AddComponent<TrailMarker>();
        marker.raycastTarget=false;
        marker.color=FunRuntime.Tint(style.Rgb);
        F.SetCentered(marker.rectTransform,Vector2.one*Mathf.Max(12,diameter+4),start);
        var drag=field.gameObject.AddComponent<MoveOrigin>();
        drag.Move=position=>
        {
            var local=(position-field.rectTransform.rect.center)/scale;
            const int limit=TrailStyle.AnchorLimit;
            style.AnchorX=Mathf.Clamp(Mathf.RoundToInt(local.x*1000),-limit,limit);
            style.AnchorY=Mathf.Clamp(Mathf.RoundToInt(local.y*1000),-limit,limit);
            marker.rectTransform.anchoredPosition=sample.rectTransform.anchoredPosition=TrailAnchor.Offset(style)*scale;
            _addon.TrailChanged();
        };
        _height+=height+8;
        if (animate)
        {
            var tracker=new TrailPose();
            var center=(Vector2)idle.GetBounds().center;
            void Show(tk2dSpriteDefinition frame,bool editing)
            {
                drag.enabled=editing;
                var bounds=frame.GetBounds();
                portrait.Uv=frame.uvs;
                portrait.SetVerticesDirty();
                F.SetCentered(portrait.rectTransform,(Vector2)bounds.size*scale,((Vector2)bounds.center-center)*scale);
                var point=tracker.Locate(idle,frame,atlas,TrailAnchor.Offset(style));
                marker.rectTransform.anchoredPosition=sample.rectTransform.anchoredPosition=(point-center)*scale;
            }
            AnimationControls(controlsTop,clips,idle,portrait,Show);
        }
        Row((T("Reset position"),()=>
        {
            var defaults=new TrailStyle();
            style.AnchorX=defaults.AnchorX;
            style.AnchorY=defaults.AnchorY;
            _addon.TrailChanged();
        }));
        return tint=>marker.color=sample.color=tint;
    }

    private static readonly string[] CommonClips =
    {
        "Run","Jump","Fall","Dash","Double Jump","Wall Slide","Attack","UpSlash","DownSlash",
        "Look Up","Look Down","Walk","Sit","Idle"
    };

    private static tk2dSpriteAnimationClip[] PreviewClips(tk2dSpriteAnimator animator)
    {
        if (!animator || !animator.Library || animator.Library.clips==null)
            return Array.Empty<tk2dSpriteAnimationClip>();
        var collection=animator.GetClipByName("Idle")?.frames?.FirstOrDefault()?.spriteCollection;
        if (!collection) return Array.Empty<tk2dSpriteAnimationClip>();
        return animator.Library.clips.Where(c=>c?.frames?.Length>0 && !string.IsNullOrEmpty(c.name) &&
                c.frames.All(f=>f!=null && f.spriteCollection==collection &&
                    ListSkinPreviewProvider.GetFrameDefinition(f)?.uvs?.Length==4))
            .OrderBy(c=>
            {
                int rank=Array.IndexOf(CommonClips,c.name);
                return rank<0 ? CommonClips.Length : rank;
            }).ThenBy(c=>c.name,StringComparer.Ordinal).ToArray();
    }

    private void AnimationControls(float top,tk2dSpriteAnimationClip[] clips,tk2dSpriteDefinition idle,
        TrailPortrait portrait,Action<tk2dSpriteDefinition,bool> show)
    {
        int index=Array.FindIndex(clips,c=>c.name==_trailClip);
        float elapsed=0;
        float width=_body.rect.width;
        var selector=F.CreateButton(_body,"Animations","",null,15);
        Box(selector,3,top,width-6,38);
        var title=selector.GetComponentInChildren<Text>();
        title.color=Accent;
        Fill(title.rectTransform,36,0,36,0);
        var arrow=Chrome.Icon(selector.transform,"Next",Accent);
        F.SetCentered(arrow.rectTransform,new Vector2(23,23),new Vector2(width*.5f-26,0));
        arrow.rectTransform.localRotation=Quaternion.Euler(0,0,-90);
        var field=(RectTransform)portrait.transform.parent;
        GameObject picker=null;
        Action<int> openPage=null;
        void TogglePicker(bool open)
        {
            if (open && !picker)
            {
                var panel=F.CreateImage(_body,"AnimationList",Chrome.Panel,true);
                Chrome.Round(panel);
                Box(panel,3,top+44,width-6,field.rect.height);
                picker=panel.gameObject;
                openPage=AnimationPages(panel.rectTransform,clips,Select);
            }
            if (picker) picker.SetActive(open);
            field.gameObject.SetActive(!open);
            arrow.rectTransform.localRotation=Quaternion.Euler(0,0,open ? 90 : -90);
            if (open) openPage(index);
        }
        var counter=F.CreateText(_body,"Frame","",14,Chrome.Ink,TextAnchor.MiddleCenter);
        Box(counter,156,_height,width-312,34);
        var home=F.CreateButton(_body,"EditOrigin",T("Edit point"),null,14);
        var play=F.CreateButton(_body,"Playback","",null,14);
        var playLabel=play.GetComponentInChildren<Text>();
        Box(home,3,_height,108,34);
        Box(play,-3,_height,108,34);
        Button Arrow(string name,bool next,float x,float y)
        {
            var button=F.CreateIconButton(_body,name,Chrome.Glyph(next ? "Next" : "Back"),null);
            Box(button,x,y,36,34);
            return button;
        }
        var back=Arrow("PreviousFrame",false,117,_height);
        var forward=Arrow("NextFrame",true,-117,_height);
        selector.onClick.AddListener(()=>TogglePicker(!picker || !picker.activeSelf));
        back.onClick.AddListener(()=>Step(-1));
        forward.onClick.AddListener(()=>Step(1));
        home.onClick.AddListener(()=>Select(-1));
        play.onClick.AddListener(()=>
        {
            TogglePicker(false);
            if (index<0) { Select(0); return; }
            _trailPaused=!_trailPaused;
            elapsed=0;
            Refresh();
        });
        _height+=42;

        void Select(int next)
        {
            TogglePicker(false);
            index=next;
            _trailFrame=0;
            _trailPaused=false;
            elapsed=0;
            Refresh();
        }
        void Step(int direction)
        {
            TogglePicker(false);
            _trailPaused=true;
            int count=clips[index].frames.Length;
            _trailFrame=(_trailFrame+direction+count)%count;
            Refresh();
        }
        void DrawFrame()
        {
            if (index<0)
            {
                counter.text="";
                show(idle,true);
                return;
            }
            var frames=clips[index].frames;
            var current=ListSkinPreviewProvider.GetFrameDefinition(frames[_trailFrame]);
            if (current?.uvs?.Length!=4) return;
            counter.text=T("Frame")+" "+(_trailFrame+1)+" / "+frames.Length;
            show(current,false);
        }
        void Refresh()
        {
            var clip=index>=0 ? clips[index] : null;
            _trailClip=clip?.name;
            _trailFrame=Mathf.Clamp(_trailFrame,0,(clip?.frames.Length ?? 1)-1);
            title.text=clip==null ? T("Starting pose") : T(clip.name)+"   ·   "+(index+1)+" / "+clips.Length;
            home.interactable=clip!=null;
            playLabel.text=clip==null || _trailPaused ? T("Play") : T("Pause");
            back.interactable=forward.interactable=clip?.frames.Length>1;
            play.interactable=clip==null || clip.frames.Length>1;
            DrawFrame();
        }
        portrait.Tick=()=>
        {
            if (index<0 || _trailPaused || !play.interactable) return;
            var clip=clips[index];
            elapsed+=Time.unscaledDeltaTime*(clip.fps>0 ? clip.fps : 12);
            int advance=(int)elapsed;
            if (advance==0) return;
            elapsed-=advance;
            _trailFrame=(_trailFrame+advance)%clip.frames.Length;
            DrawFrame();
        };
        Refresh();
    }

    private static Action<int> AnimationPages(RectTransform panel,tk2dSpriteAnimationClip[] clips,Action<int> select)
    {
        float width=panel.rect.width;
        int columns=Mathf.Clamp((int)(width/192),2,5);
        const int rows=6;
        int capacity=columns*rows;
        int last=(clips.Length-1)/capacity;
        int page=0,selected=-1;
        var previous=F.CreateIconButton(panel,"Back",Chrome.Glyph("Back"),null);
        var next=F.CreateIconButton(panel,"Next",Chrome.Glyph("Next"),null);
        var heading=F.CreateText(panel,"Page","",15,Accent,TextAnchor.MiddleCenter);
        Box(previous,10,8,40,34);
        Box(next,-10,8,40,34);
        Box(heading,56,8,width-112,34);
        var cells=new (Button Button,Text Label)[Math.Min(capacity,clips.Length)];
        float pitch=(width-14)/columns;
        for (int i=0;i<cells.Length;i++)
        {
            int slot=i;
            var button=F.CreateButton(panel,"Clip"+slot,"",()=>select(page*capacity+slot),14);
            Box(button,10+i%columns*pitch,50+i/columns*46,pitch-6,40);
            var label=button.GetComponentInChildren<Text>();
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=10;
            label.resizeTextMaxSize=14;
            cells[i]=(button,label);
        }
        void Show(int number)
        {
            page=Mathf.Clamp(number,0,last);
            previous.interactable=page>0;
            next.interactable=page<last;
            heading.text=string.Format(T("Animations   ·   Page {0} of {1}"),page+1,last+1);
            for (int i=0;i<cells.Length;i++)
            {
                int id=page*capacity+i;
                var (button,label)=cells[i];
                button.gameObject.SetActive(id<clips.Length);
                if (id>=clips.Length) continue;
                label.text=T(clips[id].name);
                label.color=id==selected ? Accent : Chrome.Ink;
                Chrome.Style(button,id==selected);
            }
        }
        previous.onClick.AddListener(()=>Show(page-1));
        next.onClick.AddListener(()=>Show(page+1));
        return id=>{ selected=id; Show(Math.Max(0,id)/capacity); };
    }

    private sealed class MoveOrigin : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        internal Action<Vector2> Move;
        public void OnPointerDown(PointerEventData data) => OnDrag(data);
        public void OnDrag(PointerEventData data)
        {
            if (data.button==PointerEventData.InputButton.Left &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                    data.position,data.pressEventCamera,out var point)) Move(point);
        }
    }

    private sealed class TrailPortrait : RawImage
    {
        internal Action Tick;
        private void Update() => Tick?.Invoke();

        internal static readonly Vector2[] MenuFrame =
        {
            new Vector2(3582,85)/4096, new Vector2(3643,85)/4096,
            new Vector2(3582,215)/4096, new Vector2(3643,215)/4096
        };
        internal Vector2[] Uv;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Uv==null) return;
            var r=rectTransform.rect;
            mesh.AddVert(r.min,color,Uv[0]);
            mesh.AddVert(new Vector2(r.xMax,r.yMin),color,Uv[1]);
            mesh.AddVert(new Vector2(r.xMin,r.yMax),color,Uv[2]);
            mesh.AddVert(r.max,color,Uv[3]);
            mesh.AddTriangle(0,2,1);
            mesh.AddTriangle(1,2,3);
        }
    }

    private sealed class TrailSample : MaskableGraphic
    {
        internal int Roundness;
        private const int Steps=24;
        private readonly Vector3[] points=new Vector3[Steps+1],buffer=new Vector3[Steps+1];

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=rectTransform.rect;
            for (int i=0;i<=Steps;i++)
            {
                float t=i/(float)Steps;
                float bend=t<.25f ? t : t<.75f ? .5f-t : t-1;
                points[i]=new Vector3(r.width*t,r.width*bend*.82f);
            }
            TrailPath.Smooth(points,buffer,Steps,Roundness);
            for (int i=0;i<=Steps;i++)
            {
                var tangent=(points[Math.Min(i+1,Steps)]-points[Math.Max(i-1,0)]).normalized;
                var normal=new Vector3(-tangent.y,tangent.x)*(r.height*.5f*(1-i/(float)Steps));
                mesh.AddVert(points[i]+normal,color,Vector2.zero);
                mesh.AddVert(points[i]-normal,color,Vector2.zero);
                if (i==0) continue;
                int j=2*i;
                mesh.AddTriangle(j-2,j,j-1);
                mesh.AddTriangle(j-1,j,j+1);
            }
            int center=mesh.currentVertCount;
            mesh.AddVert(Vector3.zero,color,Vector2.zero);
            float start=Mathf.Atan2(points[1].y,points[1].x)+Mathf.PI*.5f;
            for (int i=0;i<=12;i++)
            {
                float angle=start+Mathf.PI*i/12;
                mesh.AddVert(new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*r.height*.5f,color,Vector2.zero);
                if (i>0) mesh.AddTriangle(center,center+i+1,center+i);
            }
        }
    }

    private sealed class TrailMarker : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float radius=rectTransform.rect.width*.5f;
            void Ring(float outer,float inner,Color tint)
            {
                int first=mesh.currentVertCount;
                for (int i=0;i<=40;i++)
                {
                    float angle=i*Mathf.PI/20;
                    var dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    mesh.AddVert(dir*outer,tint,Vector2.zero);
                    mesh.AddVert(dir*inner,tint,Vector2.zero);
                    if (i==0) continue;
                    int j=first+2*i;
                    mesh.AddTriangle(j-2,j-1,j);
                    mesh.AddTriangle(j,j-1,j+1);
                }
            }
            Ring(radius,radius-1,Color.black);
            Ring(radius-1,radius-2,Color.white);
            Ring(radius-2,radius-4,color);
            Ring(3,0,Color.black);
            Ring(2,0,Color.white);
        }
    }
}
