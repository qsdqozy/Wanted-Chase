using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Game : Control
{
    const float W = 1280f, H = 720f;
    static readonly Color Bg = new("#121a24");
    static readonly Color Text = new("#e9edf4");
    static readonly Color Muted = new("#91a0b4");
    static readonly Color Gold = new("#f5ba56");
    static readonly Color Green = new("#79d7ad");
    static readonly Color Red = new("#f07171");
    static readonly string[] Names={"ВАЗ-2107","Lada Priora","Toyota Mark II","BMW M3 E46","Nissan GT-R R35","Lamborghini Huracán","Bugatti Chiron"};
    static readonly int[] Costs={0,240,530,850,1200,1750,2300};
    static readonly float[] Speeds={230,263,287,308,321,344,360};
    static readonly float[] Turning={3.65f,3.45f,3.25f,3.95f,3.4f,3.75f,3.05f};
    static readonly float[] Healths={78,82,92,80,103,71,94};
    static readonly string[] Maps={"Зимняя","Летний пляж","Токио","Осенний перевал"};
    static readonly string[] Tags={"СУРГУТ   /   01","СОЧИ   /   02","СИБУЯ   /   03","АЛТАЙ   /   04"};
    static readonly string[] Stats={"Скорость","Управляемость","Прочность"};
    static readonly int[] Prices={100,200,350};
    readonly int[] levels=new int[21];
    Texture2D cars=null!, tracks=null!;
    float Stat(int car,int kind) => kind switch {
        0=>Speeds[car]+12*levels[3*car],
        1=>Turning[car]+.25f*levels[3*car+1],
        _=>Healths[car]+15*levels[3*car+2]
    };
    void Upgrade(int kind)
    {
        int index=preview*3+kind, level=levels[index];
        if(!unlocked[preview]) { ShowToast("Сначала купи машину"); return; }
        if(level>=3) return;
        if(money<Prices[level]) { ShowToast("Не хватает монет"); return; }
        money-=Prices[level];
        levels[index]++;
        SaveGame();
    }
    static readonly Color Ice = new("#55e6ff"), Lime = new("#ccff54");
    static readonly string[] Powers = {"ЩИТ","ОЧКИ ×2","НИТРО","РЕМОНТ"};
    static readonly Color[] Tints = {Ice,Gold,new("#d69aff"),Green};
    readonly float[] timers = new float[3];
    int bonus = -1, nextBonus, preview = 0;
    Vector2 bonusPoint;
    float bonusDelay, bonusLife;
    int Mult => timers[1] > 0 ? 2 : 1;
    int Heat => Math.Min(5,1+(int)(time/22));
    bool Shield => timers[0]>0;

    void UpdateBonus(float dt)
    {
        for(int i=0;i<3;i++) timers[i]=Math.Max(0,timers[i]-dt);
        if(bonus<0)
        {
            bonusDelay-=dt;
            if(bonusDelay>0) return;
            for(int i=0;i<32;i++)
            {
                bonusPoint=RandomPlace();
                if(player.DistanceTo(bonusPoint)>145 && pickups.All(p=>p.DistanceTo(bonusPoint)>55)) break;
            }
            bonus=nextBonus;
            nextBonus=(nextBonus+1)%4;
            bonusLife=10;
        }
        bonusLife-=dt;
        if(player.DistanceTo(bonusPoint)<32)
        {
            Sfx("pickup");
            if(bonus==3) health=Math.Min(Stat(chosen,2),health+35);
            else timers[bonus]=bonus==0?5:bonus==1?10:4;
            bonus=-1;
            bonusDelay=5;
        }
        else if(bonusLife<=0) {bonus=-1;bonusDelay=2;}
    }
    readonly Random rng = new();
    readonly List<Cop> cops = new();
    readonly List<Particle> trails = new();
    readonly List<Vector2> pickups = new();
    Font font = null!;
    Vector2 player = new(W/2, H/2), velocity = Vector2.Up * 240;
    Vector2 mouse = new(W/2, H/2-180);
    float angle = -Mathf.Pi/2, health, time, spawnTimer, invuln, skidTimer, score;
    int collisions, coinsRun, money, best, chosen, location;
    bool[] unlocked = new bool[Names.Length];
    bool drifting;
    string screen = "menu";
    string toast = "";
    float toastTime;

    class Cop
    {
        public Vector2 Pos, Velocity;
        public float Angle;
        public bool Heavy;
    }
    class Particle
    {
        public Vector2 Pos;
        public float Life;
        public bool Smoke;
        public bool Explosion;
        public float MaxLife = 1.0f;
        public Vector2 Velocity;
    }
    bool fullscreen=true;
    bool paused, music=true, effects=true, away;
    float countdown, goTime, impactDelay;
    readonly Dictionary<string,AudioStreamPlayer> sounds=new();

    void SetupAudio()
    {
        foreach(string name in new[]{"night","motor","slide","siren","coin","pickup","crash","boom","tick","go"})
        {
            var sound=new AudioStreamPlayer {Stream=GD.Load<AudioStream>("res://Audio/"+name+".wav"),VolumeDb=-9f};
            AddChild(sound);
            sounds[name]=sound;
        }
    }

    void Sfx(string name)
    {
        if(effects && !away && !paused) sounds[name].Play();
    }

    void Loop(string name,bool enabled,float db,float pitch=1f)
    {
        var sound=sounds[name];
        if(!enabled || away)
        {
            if(sound.Playing) sound.Stop();
            return;
        }
        sound.VolumeDb=db;
        sound.PitchScale=pitch;
        if(!sound.Playing) sound.Play();
    }

    void MixAudio()
    {
        bool driving=screen=="play" && !paused && countdown<=0 && effects;
        Loop("night",music,paused ? -23f : -14f);
        Loop("motor",driving,-21f,Mathf.Clamp(velocity.Length()/250f,.68f,1.8f));
        Loop("slide",driving && drifting,-19f);
        float distance=600f;
        if(driving)
            foreach(var cop in cops) distance=Mathf.Min(distance,player.DistanceTo(cop.Pos));
        Loop("siren",driving && cops.Count>0,-23f-distance*.024f);
    }

    void StopEffects()
    {
        foreach(var pair in sounds) if(pair.Key!="night") pair.Value.Stop();
    }

    void SetPause(bool value)
    {
        paused=value;
        if(paused) StopEffects();
    }

    void AudioButtons(float x,float y,float width)
    {
        Button(music?"МУЗЫКА ВКЛ":"МУЗЫКА ВЫКЛ",x,y,width,46);
        Button(effects?"ЗВУКИ ВКЛ":"ЗВУКИ ВЫКЛ",x+460-width,y,width,46);
    }

    void AudioClick(Vector2 p,float x,float y,float width)
    {
        if(Hit(p,x,y,width,46)) music=!music;
        else if(Hit(p,x+460-width,y,width,46))
        {
            effects=!effects;
            if(!effects) StopEffects();
        }
        else return;
        SaveGame();
    }

    class SaveState
    {
        public bool Fullscreen {get;set;}=true;
        public bool Music {get;set;}=true;
        public bool Effects {get;set;}=true;
        public int Selected {get;set;}
        public int[] Levels {get;set;} = Array.Empty<int>();
        public int MapIndex {get;set;}
        public int Money { get; set; }
        public int Best { get; set; }
        public bool[] Unlocked { get; set; } = {true,false,false,false};
    }

    public override void _Ready()
    {
        font = ThemeDB.FallbackFont;
        cars=GD.Load<Texture2D>("res://Cars.png");
        tracks=GD.Load<Texture2D>("res://Tracks.png");
        unlocked[0]=true;
        LoadGame();
        ApplyWindowMode();
        SetupAudio();
        GetWindow().FocusExited += () => {
            away=true;
            if(screen=="play") SetPause(true);
            else StopEffects();
            sounds["night"].Stop();
        };
        GetWindow().FocusEntered += () => away=false;
        SetProcess(true);
        SetProcessInput(true);
    }

    public override void _Process(double delta)
    {
        var dt = Mathf.Min((float)delta, .045f);
        if (screen=="play" && !paused)
        {
            if(countdown>0)
            {
                int previous=Mathf.CeilToInt(countdown);
                countdown=Mathf.Max(0f,countdown-(float)delta);
                if(countdown<=0) {goTime=.72f;Sfx("go");}
                else if(Mathf.CeilToInt(countdown)<previous) Sfx("tick");
            }
            else
            {
                goTime-=dt;
                impactDelay-=dt;
                UpdateGame(dt);
            }
        }
        MixAudio();
        toastTime -= dt;
        QueueRedraw();
    }

    void ApplyWindowMode()
    {
        GetWindow().Mode=fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion motion) mouse = ToGame(motion.Position);
        if (e is InputEventMouseButton click && click.ButtonIndex == MouseButton.Left && click.Pressed)
        {
            var p = ToGame(click.Position);
            if (screen == "menu")
            {
                if(Hit(p,68,362,460,68)) StartGame();
                else if(Hit(p,68,446,222,58)){ preview=chosen;screen="garage"; }
                else if(Hit(p,306,446,222,58)) screen="maps";
                else if(Hit(p,68,520,460,55)) screen="rules";
                else AudioClick(p,68,587,222);
            }
            else if(screen=="play" && paused)
            {
                if(Hit(p,410,256,460,54)) SetPause(false);
                else if(Hit(p,410,324,460,54)) {FinishGame();StartGame();}
                else if(Hit(p,410,392,460,54)) {FinishGame();screen="menu";}
                else AudioClick(p,410,466,222);
            }
            else if(screen=="garage" || screen=="maps" || screen=="rules")
            {
                if(Hit(p,52,36,140,48)) { screen="menu"; toastTime=0; return; }
                if(screen=="maps")
                {
                    for(int i=0;i<4;i++)
                        if(Hit(p,52+i%2*596,111+i/2*284,580,268))
                        {location=i;SaveGame();screen="menu";break;}
                }
                else if(screen=="garage")
                {
                    for(int i=0;i<7;i++)
                        if(Hit(p,52,113+i*80,420,72)) preview=i;
                    for(int i=0;i<3;i++)
                        if(Hit(p,1004,369+i*71,187,51)) Upgrade(i);
                    if(Hit(p,540,601,651,55))
                    {
                        if(!unlocked[preview] && money<Costs[preview]) ShowToast("Не хватает монет");
                        else
                        {
                            if(!unlocked[preview]) money-=Costs[preview];
                            unlocked[preview]=true; chosen=preview;
                            SaveGame(); ShowToast("Выбрано • "+Names[chosen]);
                        }
                    }
                }
            }
            else if (screen == "over")
            {
                if (Hit(p,420,505,440,64)) StartGame();
                if (Hit(p,420,584,440,60)) screen="menu";
            }
        }
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode==Key.F11 || (k.AltPressed && k.Keycode==Key.Enter))
            {
                fullscreen=!fullscreen;
                ApplyWindowMode();
                SaveGame();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (k.Keycode == Key.Escape && screen != "menu") { if(screen=="play") SetPause(!paused); else screen="menu"; }
            if (k.Keycode == Key.R && screen == "over") StartGame();
        }
    }
    Vector2 ToGame(Vector2 p) => new(p.X * W/Mathf.Max(Size.X,1),p.Y*H/Mathf.Max(Size.Y,1));
    static bool Hit(Vector2 p,float x,float y,float w,float h) => p.X>=x && p.X<=x+w && p.Y>=y && p.Y<=y+h;
    void ShowToast(string s) {toast=s;toastTime=2.2f;}

    void StartGame()
    {
        paused=false; countdown=3f; goTime=0; drifting=false; impactDelay=0;
        StopEffects();
        Sfx("tick");
        screen="play"; player=new(W/2,H/2); velocity=Vector2.Up*Stat(chosen,0);
        angle=-Mathf.Pi/2; health=Stat(chosen,2); time=0;score=0;coinsRun=0;collisions=0;
        Array.Clear(timers,0,3); bonus=-1; nextBonus=0; bonusDelay=3; toastTime=0;
        spawnTimer=1.2f; invuln=1f; skidTimer=0;
        cops.Clear();trails.Clear();pickups.Clear();
        for (int i=0;i<4;i++) pickups.Add(RandomPlace());
        mouse=ToGame(GetLocalMousePosition());
    }
    Vector2 RandomPlace() => new(rng.Next(90,1190),rng.Next(138,620));
    Vector2 Clamp(Vector2 v) => new(Mathf.Clamp(v.X,48,W-48),Mathf.Clamp(v.Y,95,H-38));
    void UpdateGame(float dt)
    {
        time+=dt;invuln-=dt;spawnTimer-=dt;skidTimer-=dt;
        UpdateBonus(dt);
        drifting=Input.IsKeyPressed(Key.Space);
        // Forward motion is unconditional. Space increases sideways sliding but never stops the car.
        float turnRate=Stat(chosen,1)*(timers[2]>0?1.16f:1f)* (drifting?1.52f:1f);
        float aim=Mathf.Atan2(mouse.Y-player.Y,mouse.X-player.X);
        float diff=Mathf.Wrap(aim-angle,-Mathf.Pi,Mathf.Pi);
        angle+=Mathf.Clamp(diff,-turnRate*dt,turnRate*dt);
        Vector2 forward=Vector2.Right.Rotated(angle);
        float targetSpeed=Stat(chosen,0)*(timers[2]>0?1.27f:1f)*(drifting ? .88f : 1f);
        Vector2 wantedVelocity=forward*targetSpeed;
        velocity=velocity.Lerp(wantedVelocity,Mathf.Clamp(dt*(drifting?1.45f:6.5f),0,1));
        player+=velocity*dt;
        if(!Shield && impactDelay<=0 && (player.X<38 || player.X>W-38 || player.Y<92 || player.Y>H-34))
        {
            Sfx("crash"); impactDelay=.6f;
        }
        if (player.X<38 || player.X>W-38) {player.X=Mathf.Clamp(player.X,38,W-38);velocity.X*=-.6f;if(!Shield) health-=dt*18;}
        if (player.Y<92 || player.Y>H-34) {player.Y=Mathf.Clamp(player.Y,92,H-34);velocity.Y*=-.6f;if(!Shield) health-=dt*18;}
        if (skidTimer<=0 && drifting)
        { trails.Add(new Particle{Pos=player-forward*16,Life=1.2f,Smoke=true});skidTimer=.035f; }
        foreach(var t in trails) { t.Life-=dt; t.Pos+=t.Velocity*dt; }
        trails.RemoveAll(p=>p.Life<=0);
        if (trails.Count>220) trails.RemoveRange(0,trails.Count-220);
        if (spawnTimer<=0)
        {
            if (cops.Count<Mathf.Min(12,2+(int)(time/10))) SpawnCop();
            spawnTimer=Mathf.Max(1.0f,3.25f-time*.016f);
        }
        for (int i=cops.Count-1;i>=0;i--)
        {
            Cop c=cops[i];
            Vector2 to=player-c.Pos;
            if(!c.Heavy && time>22 && i%3==0) to+=velocity*.27f;
            float desired=to.Angle();
            float d=Mathf.Wrap(desired-c.Angle,-Mathf.Pi,Mathf.Pi);
            c.Angle+=Mathf.Clamp(d,-dt*(c.Heavy?1.8f:2.55f),dt*(c.Heavy?1.8f:2.55f));
            c.Velocity=c.Velocity.Lerp(Vector2.Right.Rotated(c.Angle)*(c.Heavy?188f:214f+Mathf.Min(time*1.15f,68f)),Mathf.Clamp(dt*3f,0,1));
            c.Pos+=c.Velocity*dt;
            c.Pos=Clamp(c.Pos);
            if (c.Pos.DistanceTo(player)<32 && invuln<=0 && !Shield)
            {
                Sfx("crash");
                health-=(c.Heavy?65f:43f);invuln=.75f;
                velocity+=(player-c.Pos).Normalized()*145;
                trails.Add(new Particle{Pos=player,Life=.45f,MaxLife=.45f});
                if (health<=0) {FinishGame();return;}
            }
        }
        // Удаляем пару и заново начинаем поиск, чтобы не обращаться к удалённому индексу.
        for(int i=cops.Count-1;i>0;i--)
        {
            for(int j=i-1;j>=0;j--)
            {
                Cop a=cops[i], b=cops[j];
                if(a.Pos.DistanceTo(b.Pos)>=34 || (a.Velocity-b.Velocity).Length()<=50) continue;
                Sfx("boom");
                AddExplosion((a.Pos+b.Pos)*.5f);
                cops.RemoveAt(i); cops.RemoveAt(j);
                collisions++; coinsRun+=20; score+=150*Mult;
                i=cops.Count;
                break;
            }
        }
        for (int i=pickups.Count-1;i>=0;i--)
        {
            if(pickups[i].DistanceTo(player)<26)
            {Sfx("coin");coinsRun+=10;score+=30*Mult;pickups[i]=RandomPlace();}
        }
        score+=dt*(drifting && Mathf.Abs(diff)>.22f ? 20 : 12)*Mult;
        if(health<=0) FinishGame();
    }
    void AddExplosion(Vector2 where)
    {
        // Expanding fiery ring and sparks; visual effect only, no extra damage to player.
        trails.Add(new Particle {Pos=where, Life=.68f, MaxLife=.68f, Explosion=true});
        for(int i=0;i<16;i++)
        {
            float a=(float)(rng.NextDouble()*Mathf.Tau);
            float speed=rng.Next(95,245);
            trails.Add(new Particle {Pos=where, Life=.45f+(float)rng.NextDouble()*.35f,
                MaxLife=.8f, Velocity=Vector2.Right.Rotated(a)*speed});
        }
    }
    void SpawnCop()
    {
        int edge=rng.Next(4);
        Vector2 spawn=edge switch {0=>new(40,rng.Next(90,650)),1=>new(1240,rng.Next(90,650)),2=>new(rng.Next(40,1240),85),_=>new(rng.Next(40,1240),675)};
        if(spawn.DistanceTo(player)<200 || cops.Any(other=>other.Pos.DistanceTo(spawn)<72)) return;
        var c=new Cop{Pos=spawn,Angle=(player-spawn).Angle(),Heavy=time>43 && rng.NextDouble()<.25};
        c.Velocity=Vector2.Right.Rotated(c.Angle)*140;
        cops.Add(c);
    }
    void FinishGame()
    {
        if(screen!="play") return;
        paused=false; screen="over";
        int earned=coinsRun+(int)(time*1.8f);
        money+=earned;
        best=Math.Max(best,(int)score);
        SaveGame();
    }
    void LoadGame()
    {
        try
        {
            if (!FileAccess.FileExists("user://wanted_save.json")) return;
            using var f=FileAccess.Open("user://wanted_save.json",FileAccess.ModeFlags.Read);
            var json=f.GetAsText();
            var state=JsonSerializer.Deserialize<SaveState>(json);
            if(state is null)return;
            fullscreen=state.Fullscreen; music=state.Music; effects=state.Effects;
            money=Math.Max(0,state.Money);best=Math.Max(0,state.Best);
            // В 0.2 и 0.3 первые четыре позиции были общими машинами.
            bool[] old=state.Unlocked ?? Array.Empty<bool>();
            bool legacy=old.Length==11 || old.Length==4;
            if(legacy)
            {
                int[] refund={0,350,900,1600};
                for(int i=1;i<4;i++) if(old[i]) money+=refund[i];
                if(old.Length==11) Array.Copy(old,4,unlocked,0,7);
            }
            else if(old.Length==7) Array.Copy(old,unlocked,7);
            unlocked[0]=true;
            int selected=state.Selected-(legacy?4:0);
            chosen=selected>=0 && selected<7 && unlocked[selected]?selected:0;
            location=legacy?0:Math.Clamp(state.MapIndex,0,3);
            if(!legacy && state.Levels!=null && state.Levels.Length==levels.Length)
                for(int i=0;i<levels.Length;i++) levels[i]=Math.Clamp(state.Levels[i],0,3);
            f.Close();
            if(legacy)
            {
                using var backup=FileAccess.Open("user://wanted_before_04.json",FileAccess.ModeFlags.Write);
                if(backup!=null) backup.StoreString(json);
                SaveGame();
            }
        }
        catch(Exception ex){GD.PrintErr("Save load: "+ex.Message);}
    }
    void SaveGame()
    {
        try
        {
            using var f=FileAccess.Open("user://wanted_save.json",FileAccess.ModeFlags.Write);
            f.StoreString(JsonSerializer.Serialize(new SaveState{Fullscreen=fullscreen,Music=music,Effects=effects,Levels=levels,Selected=chosen,MapIndex=location,Money=money,Best=best,Unlocked=unlocked}));
        }
        catch(Exception ex){GD.PrintErr("Save: "+ex.Message);}
    }

    public override void _Draw()
    {
        // Scale all vector art to the actual viewport so Russian labels do not collapse into narrow columns.
        DrawSetTransform(Vector2.Zero,0,new Vector2(Size.X/W,Size.Y/H));
        DrawRect(new Rect2(0,0,W,H),Bg);
        if (screen=="play" || screen=="over") DrawWorld();
        if (screen=="play") {DrawHud();DrawRaceOverlay();}
        if (screen=="menu") DrawMenu();
        if (screen=="garage") DrawGarage();
        if (screen=="maps") DrawMaps();
        if (screen=="rules") DrawRules();
        if (screen=="over") DrawOver();
        if (toastTime>0) {Panel(430,25,420,46,new Color("#354b62"));Label(toast,640,55,18,Text,true);}
        DrawSetTransform(Vector2.Zero,0,Vector2.One);
    }
    void Panel(float x,float y,float w,float h,Color c) => DrawRect(new Rect2(x,y,w,h),c);
    void Label(string s,float x,float y,int size=20,Color? c=null,bool center=false)
    {
        Color col=c??Text;
        if(center) x-=font.GetStringSize(s,HorizontalAlignment.Left,-1,size).X/2;
        DrawString(font,new Vector2(x,y),s,HorizontalAlignment.Left,-1,size,col);
    }
    void Button(string text,float x,float y,float w,float h,bool active=false)
    {
        bool hover=Hit(ToGame(GetLocalMousePosition()),x,y,w,h);
        Panel(x,y,w,h,active?(hover?Colors.White:Lime):hover?new Color("#34485b"):new Color("#213040"));
        Panel(x,y,4,h,active?Ice:hover?Lime:Muted);
        Label(text,x+w/2,y+h/2+7,20,active?Bg:Text,true);
    }
    void Track(int map,Rect2 target)
    {
        Rect2 src=new Rect2((map%2)*836+3,(map/2)*470+4,830,462);
        DrawTextureRectRegion(tracks,target,src);
    }
    void DrawBackground()
    {
        Track(location,new Rect2(0,66,W,H-66));
        Panel(0,66,W,H-66,new Color(Bg,location==1 ? .18f : .08f));
        DrawRect(new Rect2(19,70,W-38,H-88),new Color(Text,.48f),false,2);
        if(location==0)
            for(int i=0;i<95;i++)
                DrawCircle(new((i*379+time*8)%1280,70+(i*71+time*23)%650),i%3*.55f+.55f,new Color(Text,.56f));
        if(location==2)
            for(int i=0;i<85;i++)
            {
                Vector2 drop=new((i*347+time*75)%1280,70+(i*137+time*410)%650);
                DrawLine(drop,drop+new Vector2(2,10),new Color(Ice,.20f),1);
            }
    }
    void DrawWorld()
    {
        DrawBackground();
        foreach(var p in pickups)
        {
            DrawCircle(p,14,new Color("#a87830"));DrawCircle(p,10,Gold);
            Label("$",p.X,p.Y+6,17,Bg,true);
        }
        foreach (var t in trails)
        {
            if(t.Smoke)
                DrawCircle(t.Pos,Mathf.Max(2,9*(t.Life/1.2f)),new Color(.75f,.8f,.87f,.21f*t.Life));
            else if(t.Explosion)
            {
                float progress=1f-Mathf.Clamp(t.Life/t.MaxLife,0,1);
                float radius=10f+60f*progress;
                DrawArc(t.Pos,radius,0,Mathf.Tau,40,new Color(1f,.48f,.08f,(1f-progress)*.95f),5f);
                DrawCircle(t.Pos,Mathf.Max(2,26f*(1-progress)),new Color(1f,.75f,.23f,(1-progress)*.85f));
            }
            else if(t.Velocity.LengthSquared()>1f)
                DrawCircle(t.Pos,Mathf.Max(1f,5f*t.Life/t.MaxLife),new Color(1f,.68f,.18f,Mathf.Clamp(t.Life/t.MaxLife,0,1)));
            else
                DrawCircle(t.Pos,27f*Mathf.Clamp(t.Life/t.MaxLife,0,1),new Color(1f,.65f,.2f,.55f*t.Life/t.MaxLife));
        }
        if(bonus>=0)
        {
            Color tint=Tints[bonus];
            DrawCircle(bonusPoint,25+2*Mathf.Sin(time*6),new Color(tint,.21f));
            DrawCircle(bonusPoint,20,Bg);
            DrawArc(bonusPoint,19,-1.57f,-1.57f+Mathf.Tau*bonusLife/10,48,tint,3);
            BonusIcon(bonus,bonusPoint);
            Panel(bonusPoint.X-41,bonusPoint.Y+23,82,21,Bg);
            Label(Powers[bonus],bonusPoint.X,bonusPoint.Y+38,13,tint,true);
        }
        if(Shield) {DrawCircle(player,34,new Color(Ice,.16f));DrawArc(player,34,0,Mathf.Tau,48,Ice,3);}
        if(timers[2]>0) DrawLine(player,player-Vector2.Right.Rotated(angle)*42,Tints[2],6);
        foreach(var c in cops) Car(c.Pos,c.Angle,7,c.Heavy?59:48,c.Heavy);
        Car(player,angle,chosen,50);
        if(invuln>0 && screen=="play") DrawArc(player,32,0,Mathf.Tau,40,new Color(.3f,1f,.6f,.25f),3);
    }
    void BonusIcon(int type,Vector2 p)
    {
        Color c=Tints[type];
        if(type==1)
        {
            Vector2[] star=new Vector2[10];
            for(int i=0;i<10;i++) star[i]=p+Vector2.Up.Rotated(Mathf.Tau*i/10)*(i%2==0?14:7);
            DrawColoredPolygon(star,c);
            return;
        }
        Vector2 fit=new(Size.X/W,Size.Y/H);
        DrawSetTransform(p*fit,0,fit);
        if(type==0)
        {
            DrawColoredPolygon(new Vector2[]{new(0,-12),new(10,-8),new(9,2),new(6,8),new(0,12),new(-6,8),new(-9,2),new(-10,-8)},c);
            DrawLine(new(-5,0),new(-1,4),Bg,2.4f);
            DrawLine(new(-1,4),new(5,-4),Bg,2.4f);
        }
        else if(type==2)
            DrawColoredPolygon(new Vector2[]{new(2,-12),new(-9,2),new(-1,2),new(-4,12),new(10,-3),new(2,-3),new(6,-12)},c);
        else
        {
            DrawLine(new(-8,8),new(5,-5),c,5);
            DrawCircle(new(5,-5),6,c);
            DrawLine(new(5,-5),new(11,-11),Bg,5);
            DrawCircle(new(-8,8),3.6f,c);DrawCircle(new(-8,8),1.5f,Bg);
        }
        DrawSetTransform(Vector2.Zero,0,fit);
    }
    void Car(Vector2 pos,float heading,int id,float height,bool heavy=false)
    {
        Vector2 fit=new(Size.X/W,Size.Y/H);
        DrawSetTransform(pos*fit,heading+Mathf.Pi/2,fit);
        float width=height*418/460;
        Rect2 region=new((id%4)*418,(id/4)*470+5,418,460);
        DrawTextureRectRegion(cars,new Rect2(-width/2+height*.035f,-height*.45f,width,height),region,new Color(0,0,0,.52f));
        DrawTextureRectRegion(cars,new Rect2(-width/2,-height/2,width,height),region,heavy?new Color("#a2b3cc"):Colors.White);
        if(id==7)
        {
            bool flash=(int)(time*7)%2==0;
            DrawCircle(new(flash?-5:5,-2),11,new Color(flash?Red:Ice,.39f));
            Panel(flash?-7:1,-4,6,3,Colors.White);
            if(heavy)Panel(-9,10,18,3,Gold);
        }
        DrawSetTransform(Vector2.Zero,0,fit);
    }
    void DrawRaceOverlay()
    {
        if(paused)
        {
            Panel(0,0,W,H,new Color(Bg,.76f));
            Panel(374,135,532,450,Bg);
            Panel(374,135,532,5,Lime);
            Label("ПАУЗА",640,213,46,Lime,true);
            Button("ПРОДОЛЖИТЬ",410,256,460,54,true);
            Button("НАЧАТЬ ЗАНОВО",410,324,460,54);
            Button("В ГЛАВНОЕ МЕНЮ",410,392,460,54);
            AudioButtons(410,466,222);
            Label("При выходе и повторе награда сохраняется",640,554,17,Muted,true);
        }
        else if(countdown>0)
        {
            Panel(0,0,W,H,new Color(Bg,.35f));
            Panel(531,138,218,139,new Color(Bg,.92f));
            Label(Mathf.CeilToInt(countdown).ToString(),640,244,96,Lime,true);
            Panel(531,272,218*(1-countdown/3),5,Lime);
            Label("Наведи курсор в сторону старта",640,455,23,Text,true);
        }
        else if(goTime>0)
        {
            Panel(520,110,240,54,Bg);
            Label("ПОГНАЛИ!",640,148,32,Lime,true);
        }
    }

    void DrawHud()
    {
        Panel(0,0,W,66,Bg);
        Label("WANTED",22,42,26,Lime);
        Label($"{(int)time/60:00}:{(int)time%60:00}",208,42,24);
        Label($"ОЧКИ  {(int)score}",344,41,20);
        Label($"+ {coinsRun} мон.",564,41,20,Gold);
        Label("РОЗЫСК",766,40,16,Muted);
        for(int i=0;i<5;i++)Panel(856+i*23,26,17,14,i<Heat?Red:new Color("#354253"));
        float hp=Mathf.Clamp(health/Stat(chosen,2),0,1);
        Label($"КУЗОВ   {(int)Mathf.Max(0,health)} / {(int)Stat(chosen,2)}",1030,28,15);
        Panel(1030,39,216,7,new Color("#354253"));
        Panel(1030,39,216*hp,7,hp>.45f?Green:Red);
        for(int i=0;i<3;i++) if(timers[i]>0)
        {
            float x=34+i*164;
            Panel(x,77,153,34,Bg);
            Panel(x,77,4,34,Tints[i]);
            Label($"{Powers[i]}  {timers[i]:0.0} с",x+13,100,16,Tints[i]);
        }
        if(drifting)Panel(1110,81,120,31,Bg);
        if(drifting)Label("ДРИФТ",1170,104,22,Lime,true);
        if(time<5)Panel(361,682,558,32,Bg);
        if(time<5)Label("Курсор — поворот     /     Пробел — дрифт     /     Esc — пауза",640,705,17,Text,true);
    }
    void Header(string title)
    {
        Button("НАЗАД",52,36,140,48);
        Label(title,223,72,32);
        Label($"{money} мон.",1114,69,21,Gold,true);
    }
    void DrawMenu()
    {
        Track(location,new Rect2(0,0,W,H));
        Panel(0,0,W,H,new Color(Bg,.30f));
        DrawColoredPolygon(new Vector2[]{new(0,0),new(680,0),new(562,720),new(0,720)},new Color("#0c1421f7"));
        DrawLine(new(680,0),new(562,720),Lime,4);
        for(int i=0;i<3;i++) DrawLine(new(74+i*17,82),new(86+i*17,54),Lime,9);
        Label("ПОГОНЯ    /    1.1",145,76,19,Text);
        Label("WANTED",60,198,100,Lime);
        Label("РЕКОРД",70,264,16,Muted);
        Label("БАЛАНС",316,264,16,Muted);
        Label(best.ToString(),68,308,33);
        Label($"{money} мон.",314,308,31,Gold);
        Button("НАЧАТЬ ПОГОНЮ",68,362,460,68,true);
        Button("ГАРАЖ",68,446,222,58);
        Button("КАРТЫ",306,446,222,58);
        Button("ПРАВИЛА И БОНУСЫ",68,520,460,55);
        AudioButtons(68,587,222);
        Label("Мышь — поворот     /     Пробел — дрифт",68,661,18,Text);
        Label("F11 или Alt + Enter — сменить режим экрана",68,691,17,Muted);
        DrawArc(new(940,320),235,0,Mathf.Tau,128,new Color(Text,.24f),2);
        DrawArc(new(940,320),235,-1.7f,-.7f,44,Lime,5);
        Car(new(940,318),-2.25f,chosen,425);
        Panel(728,573,424,98,new Color("#0c1421ef"));
        Panel(728,573,5,98,Lime);
        Label(Names[chosen],755,617,28);
        Label(Maps[location]+"   /   "+Tags[location],756,649,16,Ice);
    }
    void DrawGarage()
    {
        Header("ГАРАЖ");
        for(int i=0;i<7;i++)
        {
            float y=113+i*80;
            Panel(52,y,420,72,i==preview?new Color("#30445a"):new Color("#1c2938"));
            if(i==preview)Panel(52,y,4,72,Lime);
            Car(new(96,y+36),-1.57f,i,63);
            Label(Names[i],139,y+32,20);
            Label(i==chosen?"За рулём":unlocked[i]?"В гараже":Costs[i]+" мон.",140,y+55,15,unlocked[i]?Lime:Gold);
        }
        Panel(500,113,728,553,new Color("#1a293a"));
        Track(location,new Rect2(500,113,728,227));
        Panel(500,113,728,227,new Color(Bg,.51f));
        Panel(500,113,330,227,new Color(Bg,.69f));
        Label("МОДЕЛЬ   /   0"+(preview+1),540,185,16,Lime);
        Label(Names[preview],538,232,25);
        Label(unlocked[preview]?"Доступна прокачка":"Купи для прокачки",540,272,17,Text);
        Car(new(1015,222),-.19f,preview,271);
        string[] gains={"+12","+0,25","+15"};
        for(int i=0;i<3;i++)
        {
            int lv=levels[3*preview+i];
            float y=369+i*71;
            Label(Stats[i],540,y+23,19);
            Label(Stat(preview,i).ToString("0.##"),728,y+23,19,Ice);
            for(int j=0;j<3;j++)Panel(541+j*84,y+37,78,5,j<lv?Lime:new Color("#495968"));
            if(lv<3)Label(gains[i],868,y+31,19,Lime);
            if(!unlocked[preview] || lv==3)
                Label(lv==3?"МАКСИМУМ":"ЗАКРЫТО",1097,y+32,16,Muted,true);
            else Button(Prices[lv]+" мон.",1004,y,187,51);
        }
        Button(chosen==preview?"ЗА РУЛЁМ":unlocked[preview]?"ВЫБРАТЬ":"КУПИТЬ ЗА "+Costs[preview]+" МОН.",540,601,651,55,true);
    }
    void DrawMaps()
    {
        Header("КАРТЫ");
        for(int i=0;i<4;i++)
        {
            float x=52+i%2*596, y=111+i/2*284;
            Track(i,new Rect2(x,y,580,268));
            Panel(x,y+193,580,75,new Color("#0b1421e8"));
            Label(Maps[i],x+22,y+239,26);
            Label(Tags[i],x+405,y+237,16,Text);
            if(location==i)
            {
                DrawRect(new Rect2(x,y,580,268),Lime,false,3);
                Panel(x+17,y+15,106,30,Lime);
                Label("ВЫБРАНА",x+70,y+36,14,Bg,true);
            }
        }
    }
    void DrawRules()
    {
        Header("ПРАВИЛА");
        Panel(52,111,674,555,new Color("#1b2939"));
        Panel(744,111,484,555,new Color("#1b2939"));
        string[] sections={"Управление","Погоня","Очки и монеты","Гараж"};
        string[][] rows={
            new[]{"Машина едет сама. Веди курсор в сторону поворота.","Удерживай пробел для заноса. Отпусти для сцепления.","Esc — пауза и выход с наградой. R после финиша — повтор."},
            new[]{"Край карты повреждает кузов. При нуле прочности — финиш.","Патруль снимает 43, тяжёлая машина с жёлтой полосой — 65.","Своди патрули вместе. Сильный удар уничтожит обоих."},
            new[]{"Секунда даёт 12 очков, поворот в заносе — 20 вместо 12.","Подбор монеты даёт 30 очков и 10 монет. Авария патрулей","даёт 150 очков и 20 монет. На финише ещё 1,8 монеты/с."},
            new[]{"ВАЗ-2107 бесплатный. В гараже выбери машину и нажми","на цену напротив нужного параметра. У каждой машины","свои улучшения. Три уровня стоят 100, 200 и 350 монет."}};
        for(int i=0;i<4;i++)
        {
            float y=151+i*133;
            Label(sections[i],80,y,22,Lime);
            for(int j=0;j<3;j++)Label(rows[i][j],80,y+30+25*j,18);
        }
        Label("Бонусы",774,151,22,Lime);
        Label("Наезжай на значок, пока кольцо не исчезло.",774,184,17);
        string[] effects={"5 секунд без урона от любых ударов.","10 секунд двойных очков. Монеты ×1.","Скорость выше на 27% в течение 4 с.","Сразу вернёт до 35 единиц прочности."};
        for(int i=0;i<4;i++)
        {
            float y=245+i*102;
            DrawCircle(new(799,y),23,Bg);
            BonusIcon(i,new(799,y));
            Label(Powers[i],839,y-3,19,Tints[i]);
            Label(effects[i],839,y+25,17);
        }
        Label("Выбор карты меняет оформление арены.",775,632,17,Muted);
    }
    void DrawOver()
    {
        Panel(0,0,1280,720,new Color(0.05f,.07f,.11f,.88f));
        Label("ПОГОНЯ ЗАВЕРШЕНА",640,182,43,Gold,true);
        Label($"Продержался: {time:0.0} секунд",640,257,26,Text,true);
        Label($"Очки: {(int)score}     /     Рекорд: {best}",640,311,23,Text,true);
        Label($"Столкновений полиции: {collisions}",640,365,22,Green,true);
        Label($"Получено монет: {coinsRun+(int)(time*1.8f)}",640,419,25,Gold,true);
        Button("ПОВТОРИТЬ",420,505,440,64,true);
        Button("ГЛАВНОЕ МЕНЮ",420,584,440,60);
    }
}
