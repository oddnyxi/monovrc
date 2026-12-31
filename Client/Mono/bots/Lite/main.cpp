#include <windows.h>
#include <winhttp.h>
#include <commctrl.h>
#include <commdlg.h>
#include <string>
#include <vector>
#include <map>
#include <sstream>
using std::string; using std::wstring;

static const char* TABS[]={R"~(Accounts)~",R"~(World)~",R"~(Movement)~",R"~(Chat)~",R"~(Avatar)~",R"~(Audio)~",R"~(Acting)~",R"~(Tools)~",R"~(Camera)~"};
static const std::vector<const char*> SPEC[]={
{R"~(F|user|Username)~",R"~(F|pass|Password)~",R"~(B|Log in|login|user={user};pass={pass})~",R"~(B|Register|register|user={user};pass={pass})~",R"~(F|count|Generate count|1)~",R"~(B|Generate|generateAccount|count#={count};autoLogin#=true)~",R"~(B|Start picked|startMany|)~",R"~(B|Stop picked|stopMany|)~",R"~(B|Remove picked|removeMany|)~",R"~(B|Connect all|connect|)~",R"~(B|Disconnect all|disconnect|)~",R"~(F|server|Server)~",R"~(F|key|Bot key)~",R"~(B|Set server|setServer|server={server};key={key})~",R"~(T|Auto start|autoStart|)~"},
{R"~(F|world|World ID)~",R"~(F|inst|Instance ID)~",R"~(F|type|Instance type|public)~",R"~(F|who|User to join)~",R"~(B|Travel|travel|worldId={world};instanceId={inst})~",R"~(B|Join direct|joinDirect|worldId={world};instanceId={inst})~",R"~(B|New instance|createInstance|worldId={world};instanceType={type};region=us)~",R"~(B|Join user|joinMe|who={who})~",R"~(B|Rejoin|rejoin|)~",R"~(B|Leave|leave|)~",R"~(B|Respawn|respawn|)~",R"~(T|Join unspawned|holdSpawn|)~",R"~(B|Spawn now|spawnNow|)~",R"~(B|List worlds|GET /data/worlds|)~",R"~(F|x|X|0)~",R"~(F|y|Y|0)~",R"~(F|z|Z|0)~",R"~(B|Teleport to XYZ|teleportCoords|x#={x};y#={y};z#={z})~",R"~(F|portal|Portal destination)~",R"~(F|where|Portal where)~",R"~(B|Drop portal|portal|to={portal};where={where})~",R"~(B|Clear portals|portalClear|)~"},
{R"~(F|target|Target (actor))~",R"~(F|radius|Radius|3)~",R"~(F|rpm|RPM|4)~",R"~(F|height|Height|1)~",R"~(F|spacing|Spacing|1)~",R"~(F|face|Face|in)~",R"~(B|Ring|pattern|style=ring;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Counter|pattern|style=counter;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Halo|pattern|style=halo;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Wheel|pattern|style=wheel;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Helix|pattern|style=helix;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Atom|pattern|style=atom;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Sphere|pattern|style=sphere;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Tornado|pattern|style=tornado;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Galaxy|pattern|style=galaxy;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Figure8|pattern|style=figure8;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Heart|pattern|style=heart;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Star|pattern|style=star;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Clover|pattern|style=clover;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Square|pattern|style=square;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Wave|pattern|style=wave;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Pulse|pattern|style=pulse;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Bounce|pattern|style=bounce;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Swarm|pattern|style=swarm;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Sides|pattern|style=sides;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Wings|pattern|style=wings;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Wall|pattern|style=wall;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Grid|pattern|style=grid;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Arc|pattern|style=arc;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Train|pattern|style=train;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Stairs|pattern|style=stairs;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Tower|pattern|style=tower;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Follow|pattern|style=follow;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(B|Hold|pattern|style=hold;target={target};radius#={radius};rpm#={rpm};height#={height};spacing#={spacing};face={face};copy#=false)~",R"~(T|Follow|follow|)~"},
{R"~(F|text|Message)~",R"~(B|Send|chat|text={text})~",R"~(F|lines|Repeat lines)~",R"~(F|every|Every (sec)|5)~",R"~(T|Repeat chat|repeatChat|every#={every};lines={lines})~",R"~(T|Typing indicator|sendChatbox|typing#={on};text=)~"},
{R"~(F|av|Avatar ID)~",R"~(B|Switch|switchAvatar|avatarId={av})~",R"~(B|Random|randomAvatars|)~",R"~(B|List avatars|GET /data/avatars|)~",R"~(B|Favorite|favorite|avatarId={av};on#=true)~",R"~(B|Unfavorite|favorite|avatarId={av};on#=false)~",R"~(F|avs|Mix IDs (comma))~",R"~(B|Mix avatars|mixAvatars|avatarIds#=[{avs:q}])~",R"~(F|every|Shuffle sec|30)~",R"~(T|Shuffle|shuffle|every#={every})~",R"~(F|status|Status)~",R"~(F|desc|Status text)~",R"~(B|Set status|setStatus|status={status};description={desc})~",R"~(F|name|New name)~",R"~(B|Rename|rename|name={name})~"},
{R"~(F|file|MP3 file)~",R"~(B|Select MP3...|BROWSE|)~",R"~(B|Play|song|do=play;files#=[{file:j}];file={file};repeat#=false)~",R"~(B|Loop song|song|do=play;files#=[{file:j}];file={file};repeat#=true)~",R"~(B|Stop|voiceStop|)~",R"~(B|Next|voiceNext|)~",R"~(T|Loop voice|voiceLoop|)~",R"~(T|Sync voices|voiceSync|)~",R"~(F|shape|Wave shape|sine)~",R"~(F|pitch|Pitch|440)~",R"~(F|secs|Seconds|1)~",R"~(F|vol|Volume|0.5)~",R"~(B|Set sound|sound|shape={shape};pitch#={pitch};seconds#={secs};volume#={vol})~",R"~(B|Play once|soundOnce|)~",R"~(T|Loop sound|soundLoop|)~",R"~(F|speed|Voice speed|1)~",R"~(F|mp|Voice pitch|0)~",R"~(F|bass|Bass|0)~",R"~(F|echo|Echo|0)~",R"~(F|grit|Grit|0)~",R"~(B|Apply mix|mix|speed#={speed};pitch#={mp};bass#={bass};echo#={echo};grit#={grit};volume#={vol})~"},
{R"~(F|speed|Speed|1)~",R"~(F|str|Strength|1)~",R"~(B|Dance|act|what=dance;speed#={speed};strength#={str};together#=true)~",R"~(B|Wave|act|what=wave;speed#={speed};strength#={str};together#=true)~",R"~(B|Random|act|what=random;speed#={speed};strength#={str})~",R"~(B|Stop|act|what=)~",R"~(F|target|Mimic actor)~",R"~(F|delay|Delay|0)~",R"~(B|Mimic|mimic|target={target};delay#={delay};body#=true;voice#=true;chat#=true;avatar#=true;emoji#=true)~",R"~(B|Stop mimic|mimic|target=)~"},
{R"~(F|q|Name / ID)~",R"~(B|Find user|apiLookupUser|query={q})~",R"~(B|Add friend|apiSendFriend|userId={q})~",R"~(B|Friends|apiGetFriends|)~",R"~(B|Find group|apiLookupGroup|query={q})~",R"~(B|Join group|apiJoinGroup|groupId={q})~",R"~(B|Credentials|credentials|userId={q})~",R"~(F|setup|Setup name)~",R"~(B|Save setup|saveSetup|name={setup})~",R"~(B|Use setup|useSetup|name={setup})~",R"~(B|Delete setup|deleteSetup|name={setup})~",R"~(F|region|Region|us)~",R"~(B|Save config|saveConfig|region={region})~",R"~(B|Reset config|resetConfig|)~",R"~(B|Open recordings|openFolder|)~",R"~(T|Record|record|)~",R"~(T|Fast mode|fast|)~"},
{R"~(F|target|Target actor)~",R"~(F|face|in/out/tangent/fixed|in)~",R"~(F|radius|Radius|2)~",R"~(F|rpm|Rpm|6)~",R"~(F|height|Height|1.6)~",R"~(F|phase|Phase|0)~",R"~(F|spacing|Spacing|0)~",R"~(F|x|X|0)~",R"~(F|z|Z|0)~",R"~(F|yaw|Yaw|0)~",R"~(F|pitch|Pitch|0)~",R"~(F|roll|Roll|0)~",R"~(F|spin|Spin|0)~",R"~(B|Ring|cameras|shape=ring;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Star|cameras|shape=star;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Sphere|cameras|shape=sphere;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Heart|cameras|shape=heart;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Figure8|cameras|shape=figure8;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Manual|cameras|shape=manual;on#=true;target={target};face={face};radius#={radius};rpm#={rpm};height#={height};phase#={phase};spacing#={spacing};x#={x};z#={z};yaw#={yaw};pitch#={pitch};roll#={roll};spin#={spin})~",R"~(B|Cameras off|cameras|on#=false)~"}};
struct J { char t='n'; string s; std::vector<J> a; std::map<string,J> o;
  const J* get(const char* k) const { auto i=o.find(k); return i==o.end()?nullptr:&i->second; }
  string str(const char* k) const { auto v=get(k); return v?v->s:""; } };
static void ws(const char*& p){ while(*p&&strchr(" \r\n\t,:",*p))++p; }
static string pstr(const char*& p){ string r; ++p; while(*p&&*p!='"'){ if(*p=='\\'&&p[1]){ ++p;
  if(*p=='u'){ unsigned c=0; sscanf(p+1,"%4x",&c); for(int i=0;i<4&&p[1];++i)++p; wchar_t w=(wchar_t)c; char b[4]; r.append(b,WideCharToMultiByte(CP_UTF8,0,&w,1,b,4,0,0)); }
  else r+=*p=='n'?'\n':*p=='t'?'\t':*p; } else r+=*p; ++p; } if(*p)++p; return r; }
static J parse(const char*& p){ J v; ws(p);
  if(*p=='{'){v.t='o';++p; for(ws(p);*p=='"';ws(p)){ string k=pstr(p); v.o[k]=parse(p);} if(*p)++p;}
  else if(*p=='['){v.t='a';++p; for(ws(p);*p&&*p!=']';ws(p)) v.a.push_back(parse(p)); if(*p)++p;}
  else if(*p=='"'){v.t='s';v.s=pstr(p);}
  else { while(*p&&!strchr(",}] \r\n",*p)) v.s+=*p++; }
  return v; }

static wstring W(const string& s){ int n=MultiByteToWideChar(CP_UTF8,0,s.data(),(int)s.size(),0,0); wstring w(n,0); MultiByteToWideChar(CP_UTF8,0,s.data(),(int)s.size(),&w[0],n); return w; }
static string U(const wstring& w){ int n=WideCharToMultiByte(CP_UTF8,0,w.data(),(int)w.size(),0,0,0,0); string s(n,0); WideCharToMultiByte(CP_UTF8,0,w.data(),(int)w.size(),&s[0],n,0,0); return s; }
static string Text(HWND h){ wstring w(GetWindowTextLengthW(h)+1,0); w.resize(GetWindowTextW(h,&w[0],(int)w.size())); return U(w); }
static string Q(const string& s){ string r="\""; for(unsigned char c:s){ if(c=='"'||c=='\\'){r+='\\';r+=c;} else if(c=='\n') r+="\\n"; else if(c>=32) r+=c; } return r+'"'; }


static int PORT=8090; static HINTERNET ses,con; static const int NT=9;
static HWND bots,players,logbox,status,tab; static std::vector<string> ids,actors; static string seq="0";
struct Ctl{ HWND h; int t; string cmd,args; bool toggle; };
static HWND botsLabel,playersLabel; static std::vector<Ctl> ctl; static std::vector<HWND> pages[NT]; static std::map<string,HWND> field[NT];
static bool Http(const wchar_t* verb,const wstring& path,const string& body,string& out){
  HINTERNET r=WinHttpOpenRequest(con,verb,path.c_str(),0,0,0,0); if(!r) return false;
  bool ok=WinHttpSendRequest(r,body.empty()?0:L"Content-Type: application/json\r\n",(DWORD)-1,(void*)body.data(),(DWORD)body.size(),(DWORD)body.size(),0)&&WinHttpReceiveResponse(r,0);
  out.clear(); char b[8192]; DWORD n=0; while(ok&&WinHttpReadData(r,b,sizeof b,&n)&&n) out.append(b,n);
  WinHttpCloseHandle(r); return ok; }

static void Log(const string& s){ if(GetWindowTextLengthW(logbox)>25000) SetWindowTextW(logbox,L"");
  int n=GetWindowTextLengthW(logbox); SendMessageW(logbox,EM_SETSEL,n,n); SendMessageW(logbox,EM_REPLACESEL,0,(LPARAM)W(s+"\r\n").c_str()); }


static void Fill(HWND list,const J& arr,bool isBots){
  std::vector<string>& keys=isBots?ids:actors; std::vector<string> sel;
  for(int i=0;i<(int)keys.size();++i) if(isBots?SendMessageW(list,LB_GETSEL,i,0)>0:SendMessageW(list,LB_GETCURSEL,0,0)==i) sel.push_back(keys[i]);
  SendMessageW(list,LB_RESETCONTENT,0,0); keys.clear();
  for(auto& x:arr.a){ string name=x.str(isBots?"displayName":"name"); if(name.empty()) name=x.str("username");
    int i=(int)SendMessageW(list,LB_ADDSTRING,0,(LPARAM)W(isBots?name:x.str("actor")+"  "+name).c_str());
    keys.push_back(x.str(isBots?"userId":"actor"));

    for(auto& s:sel) if(s==keys.back()) SendMessageW(list,isBots?LB_SETSEL:LB_SETCURSEL,isBots?TRUE:i,isBots?i:0); } }
static void Count(){
  SetWindowTextW(botsLabel,W("Bots: "+std::to_string(ids.size())+" (none picked = all)").c_str());
  SetWindowTextW(playersLabel,W("Players: "+std::to_string(actors.size())).c_str()); }
static void Poll(){ string out;
  if(!Http(L"GET",L"/bridge/pull?since="+W(seq),"",out)){ SetWindowTextW(status,L"Bot program not running"); return; }
  const char* p=out.c_str(); J root=parse(p); seq=root.str("seq"); SetWindowTextW(status,L"Connected");
  if(auto m=root.get("msgs")) for(auto& x:m->a){
    if(x.str("type")=="accounts") if(auto a=x.get("list")) Fill(bots,*a,true);
    if(x.str("type")=="players") if(auto a=x.get("list")) Fill(players,*a,false);
    if(x.str("type")=="log") Log(x.str("time")+" "+x.str("text"));
    Count();
    if(x.str("cmd")=="apiResult") Log(x.str("text")); } }


static void Post(const string& cmd,const string& extra){
  string out; if(!cmd.compare(0,4,"GET ")){ if(Http(L"GET",W(cmd.substr(4)),"",out)) Log(out); return; }
  string body="{\"cmd\":"+Q(cmd)+",\"ids\":["; bool first=true;
  for(int i=0;i<(int)ids.size();++i) if(SendMessageW(bots,LB_GETSEL,i,0)>0){ body+=(first?"":",")+Q(ids[i]); first=false; }
  body+="]"+extra+"}";
  if(!Http(L"POST",L"/bridge",body,out)||out.find("true")==string::npos) Log("Send failed: "+cmd); else Log("> "+cmd); }
static string Expand(string v,int t,bool on){
  size_t a; while((a=v.find('{'))!=string::npos){ size_t b=v.find('}',a); if(b==string::npos) break; string k=v.substr(a+1,b-a-1),r;
    if(k=="on") r=on?"true":"false";
    else if(k.size()>2&&k.substr(k.size()-2)==":q"){ std::istringstream in(Text(field[t][k.substr(0,k.size()-2)])); for(string p;std::getline(in,p,',');) r+=(r.empty()?"":",")+Q(p); }
    else if(k=="file:j") r=Q(Text(field[t]["file"]));
    else r=Text(field[t][k]);
    v.replace(a,b-a+1,r); } return v; }
static void Run(const Ctl& c){
  if(c.cmd=="BROWSE"){ wchar_t path[1024]=L""; OPENFILENAMEW o={}; o.lStructSize=sizeof o; o.hwndOwner=GetParent(c.h);
    o.lpstrFilter=L"MP3 files\0*.mp3\0"; o.lpstrFile=path; o.nMaxFile=1024; o.Flags=OFN_FILEMUSTEXIST|OFN_NOCHANGEDIR;
    if(GetOpenFileNameW(&o)) SetWindowTextW(field[c.t]["file"],path); return; }
  bool on=c.toggle&&SendMessageW(c.h,BM_GETCHECK,0,0)==BST_CHECKED;
  string extra; if(c.toggle&&c.args.find("{on}")==string::npos) extra=string(",\"on\":")+(on?"true":"false");
  std::istringstream in(c.args); for(string l;std::getline(in,l,';');){ size_t e=l.find('='); if(e==string::npos) continue; string k=l.substr(0,e),v=l.substr(e+1);
    bool raw=k.back()=='#'; if(raw) k.pop_back(); v=Expand(v,c.t,on); if(raw&&v.empty()) continue; extra+=","+Q(k)+":"+(raw?v:Q(v)); }
  Post(c.cmd,extra); }
static void PlayerAct(int id){
  int i=(int)SendMessageW(players,LB_GETCURSEL,0,0); if(i<0||i>=(int)actors.size()){ Log("Pick a player first"); return; }
  string a=actors[i];
  if(id==10) Post("teleportTo",",\"actor\":"+a);
  if(id==11) Post("pattern",",\"style\":\"ring\",\"target\":"+Q(a)+",\"radius\":3,\"rpm\":4,\"face\":\"in\"");
  if(id==12) Post("pattern",",\"style\":\"follow\",\"target\":"+Q(a));
  if(id==13) Post("cloneAvatar",",\"actor\":"+a);
  if(id==14) Post("mimic",",\"target\":"+Q(a)+",\"body\":true,\"voice\":true,\"chat\":true,\"avatar\":true"); }
static HWND Make(HWND p,const wchar_t* cls,const wchar_t* text,DWORD style,int x,int y,int w,int h,int id=0){
  HWND c=CreateWindowExW(0,cls,text,WS_CHILD|WS_VISIBLE|style,x,y,w,h,p,(HMENU)(INT_PTR)id,0,0);
  SendMessageW(c,WM_SETFONT,(WPARAM)GetStockObject(DEFAULT_GUI_FONT),1); return c; }
static void Show(int t){ for(int i=0;i<NT;++i) for(HWND h:pages[i]) ShowWindow(h,i==t?SW_SHOW:SW_HIDE); }
static void Build(HWND h){
  for(int t=0;t<NT;++t){
    TCITEMW it={}; it.mask=TCIF_TEXT; wstring n=W(TABS[t]); it.pszText=&n[0]; SendMessageW(tab,TCM_INSERTITEMW,t,(LPARAM)&it);
    int col=0,y=40,fc=0;
    for(const char* line:SPEC[t]){ std::vector<string> p; std::istringstream in(line); for(string s;std::getline(in,s,'|');) p.push_back(s); p.resize(4);
      if(p[0]=="F"){ if(col){col=0;y+=30;} int x=216+fc*275;
        pages[t].push_back(Make(h,L"STATIC",W(p[2]).c_str(),0,x,y+4,100,18));
        HWND e=Make(h,L"EDIT",W(p[3]).c_str(),WS_BORDER|WS_TABSTOP|ES_AUTOHSCROLL,x+104,y,160,23); pages[t].push_back(e); field[t][p[1]]=e;
        if(++fc==2){fc=0;y+=28;} }
      else { if(fc){fc=0;y+=28;} bool tg=p[0]=="T";
        HWND b=Make(h,L"BUTTON",W(p[1]).c_str(),WS_TABSTOP|(tg?BS_AUTOCHECKBOX|BS_PUSHLIKE:0),216+col*137,y,132,26,100+(int)ctl.size());
        pages[t].push_back(b); ctl.push_back({b,t,p[2],p[3],tg});
        if(++col==4){col=0;y+=30;} } } }
  Show(0); }
static LRESULT CALLBACK Proc(HWND h,UINT m,WPARAM w,LPARAM l){
  const DWORD LB=WS_BORDER|WS_VSCROLL|LBS_NOTIFY|LBS_NOINTEGRALHEIGHT;
  switch(m){
  case WM_CREATE:{
    status=Make(h,L"STATIC",L"",0,8,6,190,18);
    botsLabel=Make(h,L"STATIC",L"Bots: 0 (none picked = all)",0,8,26,190,18); bots=Make(h,L"LISTBOX",L"",LB|LBS_MULTIPLESEL,8,44,190,240);
    playersLabel=Make(h,L"STATIC",L"Players: 0",0,8,292,190,18); players=Make(h,L"LISTBOX",L"",LB,8,310,190,250);
    const wchar_t* pb[]={L"Teleport",L"Orbit",L"Follow",L"Clone avatar",L"Mimic"};
    for(int i=0;i<5;++i) Make(h,L"BUTTON",pb[i],0,8+(i%2)*97,566+(i/2)*30,93,26,10+i);
    tab=Make(h,WC_TABCONTROLW,L"",WS_CLIPSIBLINGS,208,6,568,424);
    logbox=Make(h,L"EDIT",L"",WS_BORDER|WS_VSCROLL|ES_MULTILINE|ES_READONLY,208,438,568,214);
    Build(h); SetWindowPos(tab,HWND_BOTTOM,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE); SetTimer(h,1,700,0); return 0; }
  case WM_NOTIFY: if(((NMHDR*)l)->code==TCN_SELCHANGE) Show((int)SendMessageW(tab,TCM_GETCURSEL,0,0)); return 0;
  case WM_COMMAND:{ int id=LOWORD(w); if(HIWORD(w)!=BN_CLICKED) return 0;
    if(id>=100&&id-100<(int)ctl.size()) Run(ctl[id-100]); else if(id>=10&&id<15) PlayerAct(id); return 0; }
  case WM_TIMER: Poll(); return 0;
  case WM_DESTROY: PostQuitMessage(0); return 0; }
  return DefWindowProcW(h,m,w,l); }
int WINAPI WinMain(HINSTANCE hi,HINSTANCE,LPSTR cmd,int show){
  INITCOMMONCONTROLSEX ic={sizeof ic,ICC_TAB_CLASSES}; InitCommonControlsEx(&ic);
  if(*cmd) PORT=atoi(cmd);
  ses=WinHttpOpen(L"NebulaLite",WINHTTP_ACCESS_TYPE_NO_PROXY,0,0,0); WinHttpSetTimeouts(ses,1000,1000,2000,2000);
  con=WinHttpConnect(ses,L"127.0.0.1",(INTERNET_PORT)PORT,0);
  WNDCLASSW wc={}; wc.lpfnWndProc=Proc; wc.hInstance=hi; wc.lpszClassName=L"NebulaLite"; wc.hbrBackground=(HBRUSH)(COLOR_BTNFACE+1); wc.hCursor=LoadCursor(0,IDC_ARROW);
  RegisterClassW(&wc);
  HWND h=CreateWindowW(L"NebulaLite",L"Nebula Bots Lite",WS_OVERLAPPED|WS_CAPTION|WS_SYSMENU|WS_MINIMIZEBOX|WS_CLIPCHILDREN,CW_USEDEFAULT,CW_USEDEFAULT,800,700,0,0,hi,0);
  ShowWindow(h,show); MSG m; while(GetMessageW(&m,0,0,0)){ if(!IsDialogMessageW(h,&m)){ TranslateMessage(&m); DispatchMessageW(&m);} } return 0; }
