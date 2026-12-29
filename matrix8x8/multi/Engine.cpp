// Matrix 8x8 multi-bus output insert. Derived from the SDK matrix8x8 example.
// See ../../LICENSE. No allocations, blocking calls, file access or UI in the audio loop.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstring>
#include "../../VoicemeeterRemote.h"

namespace {
constexpr int N=64, chunk=512;
struct Patch { float v[N][N]; };
struct Mixer {
    Patch pending{}, goal{}, current{};
    float input[N][chunk]{};
    std::atomic_flag busy=ATOMIC_FLAG_INIT;
    std::atomic<bool> changed{false};
    int remaining=0;

    void publish(const float *g, int enabled) {
        Patch p{};
        for(int d=0;d<N;d++){
            if(!(enabled & (1<<(d/8)))) {p.v[d][d]=1;continue;}
            for(int s=0;s<N;s++){
                float val=g[d*N+s];
                p.v[d][s]=std::isfinite(val)?std::clamp(val,0.f,1.f):0.f;
            }
        }
        while(busy.test_and_set(std::memory_order_acquire)) SwitchToThread();
        pending=p;
        changed.store(true,std::memory_order_release);
        busy.clear(std::memory_order_release);
    }
    // Only when the audio thread is stopped.
    void init(){
        current=goal=pending;
        changed=false;remaining=0;
    }
    void render(float **src,float **dst,int frames,int rate){
        if(changed.load(std::memory_order_acquire) && !busy.test_and_set(std::memory_order_acquire)){
            goal=pending; changed=false;
            busy.clear(std::memory_order_release);
            remaining=std::clamp(rate/100,1,3840);
        }
        for(int pos=0;pos<frames;){
            int n=std::min(chunk,frames-pos);
            if(remaining)n=std::min(remaining,n);
            // All sources come from the same unmodified block, even with aliased buffers.
            for(int s=0;s<N;s++)memcpy(input[s],src[s]+pos,n*sizeof(float));
            for(int d=0;d<N;d++){
                auto out=dst[d]+pos;
                std::fill_n(out,n,0.f);
                for(int s=0;s<N;s++){
                    float &a=current.v[d][s];
                    float z=goal.v[d][s];
                    const float *in=input[s];
                    if(a==z || !remaining){
                        if(z!=0)for(int k=0;k<n;k++)out[k]+=in[k]*z;
                    }else{
                        float step=(z-a)/remaining;
                        for(int k=0;k<n;k++)out[k]+=in[k]*(a+(k+1)*step);
                        a=remaining==n?z:a+n*step;
                    }
                }
            }
            remaining-=remaining?n:0;pos+=n;
        }
    }
} mixer;
std::atomic<long> state{0}, count{0};
HMODULE dll=nullptr;
bool logged=false,registered=false,started=false;
T_VBVMR_Login loginVM;
T_VBVMR_Logout logoutVM;
T_VBVMR_GetVoicemeeterType getType;
T_VBVMR_AudioCallbackRegister reg;
T_VBVMR_AudioCallbackUnregister unreg;
T_VBVMR_AudioCallbackStart startVM;
T_VBVMR_AudioCallbackStop stopVM;
bool loadVM(){
    if(dll)return true;
    wchar_t dir[MAX_PATH]={};
    if(!GetEnvironmentVariableW(L"ProgramFiles(x86)",dir,MAX_PATH-64))return false;
    wcscat_s(dir,L"\\VB\\Voicemeeter\\VoicemeeterRemote64.dll");
    auto mod=LoadLibraryExW(dir,nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32|LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR);
    if(!mod)return false;
#define BIND(f,api) if(!(f=reinterpret_cast<decltype(f)>(GetProcAddress(mod,"VBVMR_" #api)))) {FreeLibrary(mod);return false;}
    BIND(loginVM,Login) BIND(logoutVM,Logout) BIND(getType,GetVoicemeeterType)
    BIND(reg,AudioCallbackRegister) BIND(unreg,AudioCallbackUnregister)
    BIND(startVM,AudioCallbackStart) BIND(stopVM,AudioCallbackStop)
#undef BIND
    dll=mod;return true;
}
long __stdcall callback(void*,long cmd,void *data,long){
    if(cmd==VBVMR_CBCOMMAND_CHANGE || cmd==VBVMR_CBCOMMAND_ENDING){state=-6;return 0;}
    if(cmd!=VBVMR_CBCOMMAND_BUFFER_OUT || !data)return 0;
    auto b=static_cast<VBVMR_LPT_AUDIOBUFFER>(data);
    long n=b->audiobuffer_nbs;
    if(b->audiobuffer_nbi!=N || b->audiobuffer_nbo!=N || n<=0){
        int m=std::min({b->audiobuffer_nbi,b->audiobuffer_nbo,128L});
        if(n>0)for(int i=0;i<m;i++)memmove(b->audiobuffer_w[i],b->audiobuffer_r[i],n*sizeof(float));
        state=-7;return 0;
    }
    mixer.render(b->audiobuffer_r,b->audiobuffer_w,n,b->audiobuffer_sr);
    count.fetch_add(1,std::memory_order_relaxed);
    return 0;
}
}
#define EXPORT extern "C" __declspec(dllexport)
EXPORT void SetPatch(const float *g,int enabled){mixer.publish(g,enabled);}
EXPORT void Disconnect(){
    if(started){stopVM();started=false;}
    if(registered){unreg();registered=false;}
    if(logged){logoutVM();logged=false;}
    state=0;
}
EXPORT int Connect(){
    if(started)return 1;
    if(!loadVM())return -1;
    long r=loginVM();logged=r>=0;
    long t=0;
    if(r!=0){Disconnect();return -2;}
    if(getType(&t)!=0||t!=3){Disconnect();return -3;}
    char name[64]="Matrix 8x8 Multi";
    if(reg(VBVMR_AUDIOCALLBACK_OUT,callback,nullptr,name)!=0){Disconnect();return -4;}
    registered=true;mixer.init();count=0;state=1;
    if(startVM()!=0){Disconnect();return -5;}
    started=true;return 1;
}
EXPORT int State(){return state.load();}
EXPORT int Blocks(){return count.load();}

#ifdef MATRIX_TEST
#include <cassert>
#include <cstdio>
int main(){
    constexpr int F=1024;
    static float x[N][F],y[N][F],g[N*N];
    VBVMR_T_AUDIOBUFFER buf{};
    buf.audiobuffer_nbi=buf.audiobuffer_nbo=N;
    buf.audiobuffer_nbs=F;buf.audiobuffer_sr=48000;
    for(int i=0;i<N;i++){
        buf.audiobuffer_r[i]=x[i];buf.audiobuffer_w[i]=y[i];
        std::fill_n(x[i],F,(i+1)/128.f);
    }
    g[1]=1;g[1*N+1]=.25f;g[1*N+2]=.5f;
    g[16*N+20]=1;g[17*N+21]=1;g[19*N+19]=1;g[19*N+0]=.25f;
    g[63*N+18]=1;
    SetPatch(g,1|4|128);mixer.init();
    auto run=[&]{callback(nullptr,VBVMR_CBCOMMAND_BUFFER_OUT,&buf,0);};
    run();
    for(int k=0;k<F;k++){
        assert(y[0][k]==x[1][k] && y[1][k]==x[1][k]*.25f+x[2][k]*.5f);
        assert(y[16][k]==x[20][k] && y[17][k]==x[21][k] && y[18][k]==0);
        assert(y[19][k]==x[19][k]+x[0][k]*.25f && y[63][k]==x[18][k]);
        for(int i=0;i<N;i++) if(i/8!=0&&i/8!=2&&i/8!=7) assert(y[i][k]==x[i][k]);
    }
    SetPatch(g,0);run();
    assert(y[0][0]>x[0][0]&&y[0][0]<x[1][0]);
    for(int i=0;i<N;i++)assert(y[i][480]==x[i][480]);
    SetPatch(g,1|4|128);mixer.init();
    for(int i=0;i<N;i++)buf.audiobuffer_w[i]=x[i];
    run();assert(x[19][0]==20/128.f+.25f/128.f);
    puts("DSP OK: 64-channel OUT, 3 simultaneous buses, fan-out, sums, mute, bypass, ramp, in-place");
}
#endif
