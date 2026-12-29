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
struct Patch { float v[N][8]; };
// Supplemental A3 bass, independent of the eight stored gain matrices.
// Two Butterworth sections make a 4th-order Linkwitz-Riley low-pass.
struct Section {
    double b=0,a=0,c=0,u=0,v=0;
    void configure(int rate,int hz){
        double k=std::tan(3.141592653589793*hz/rate),d=1/(1+std::sqrt(2.)*k+k*k);
        b=k*k*d;a=2*(k*k-1)*d;c=(1-std::sqrt(2.)*k+k*k)*d;u=v=0;
    }
    double filter(double x){
        double y=b*x+u;u=2*b*x-a*y+v;v=b*x-c*y;
        if(std::abs(u)<1e-26)u=0;
        if(std::abs(v)<1e-26)v=0;
        return y;
    }
};
struct BassParams { int hz; float amount; };
static_assert(std::atomic<BassParams>::is_always_lock_free);
std::atomic<BassParams> bassTarget{BassParams{120,0.f}};
struct BassSend {
    Section one,two;
    float mix=0;
    int rate=0,hz=0;
    void add(float *out,const float *l,const float *r,const float *lfe,int n,int sr,float route){
        auto target=bassTarget.load(std::memory_order_relaxed);
        // Respect the A3 LFE crosspoint, including mute and clearing the page.
        target.amount*=route;
        if(sr<8000||sr>384000||(!target.amount&&!mix))return;
        if(sr!=rate||hz!=target.hz){
            rate=sr;hz=target.hz;mix=0;
            one.configure(sr,hz);two.configure(sr,hz);
        }
        // Duck immediately on original LFE even between control polls.
        for(int i=0;i<n;i++)if(lfe[i]!=0.f){target.amount=0;break;}
        float up=1.f/(sr*0.5f),down=1.f/(sr*.015f);
        for(int i=0;i<n;i++){
            mix+=std::clamp(target.amount-mix,-down,up);
            double mono=(double(l[i])+r[i])*.5;
            double low=two.filter(one.filter(std::isfinite(mono)?mono:0.));
            float room=std::max(0.f,0.98f-std::abs(out[i]));
            out[i]+=std::clamp(float(low)*mix,-room,room);
        }
        if(!mix)rate=0;
    }
};
struct Mixer {
    BassSend bass;
    Patch pending{}, goal{}, current{};
    float input[N][chunk]{};
    std::atomic_flag busy=ATOMIC_FLAG_INIT;
    std::atomic<bool> changed{false};
    int remaining=0;

    void publish(const float *g) {
        Patch p{};
        for(int d=0;d<N;d++){
            for(int s=0;s<8;s++){
                float val=g[d*8+s];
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
        bass=BassSend{};current=goal=pending;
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
                for(int s=0;s<8;s++){
                    float &a=current.v[d][s];
                    float z=goal.v[d][s];
                    const float *in=input[(d/8)*8+s];
                    if(a==z || !remaining){
                        if(z!=0)for(int k=0;k<n;k++)out[k]+=in[k]*z;
                    }else{
                        float step=(z-a)/remaining;
                        for(int k=0;k<n;k++)out[k]+=in[k]*(a+(k+1)*step);
                        a=remaining==n?z:a+n*step;
                    }
                }
            }
            bass.add(dst[19]+pos,input[16],input[17],input[19],n,rate,goal.v[19][3]);
            remaining-=remaining?n:0;pos+=n;
        }
    }
} mixer;
std::atomic<long> state{0}, count{0};
HMODULE dll=nullptr;
bool logged=false,registered=false,started=false;
T_VBVMR_GetLevel getLevel;
T_VBVMR_IsParametersDirty refresh;
T_VBVMR_Login loginVM;
T_VBVMR_Logout logoutVM;
T_VBVMR_GetVoicemeeterType getType;
T_VBVMR_AudioCallbackRegister reg;
T_VBVMR_AudioCallbackUnregister unreg;
T_VBVMR_AudioCallbackStart startVM;
T_VBVMR_AudioCallbackStop stopVM;
bool loadVM(){
    if(dll)return true;
#ifdef MATRIX_TEST_DRIVER
    auto mod=LoadLibraryExW(L"MatrixTestRemote.dll",nullptr,LOAD_LIBRARY_SEARCH_APPLICATION_DIR|LOAD_LIBRARY_SEARCH_SYSTEM32);
#else
    wchar_t dir[MAX_PATH]={};
    if(!GetEnvironmentVariableW(L"ProgramFiles(x86)",dir,MAX_PATH-64))return false;
    wcscat_s(dir,L"\\VB\\Voicemeeter\\VoicemeeterRemote64.dll");
    auto mod=LoadLibraryExW(dir,nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32|LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR);
#endif
    if(!mod)return false;
#define BIND(f,api) if(!(f=reinterpret_cast<decltype(f)>(GetProcAddress(mod,"VBVMR_" #api)))) {FreeLibrary(mod);return false;}
    BIND(getLevel,GetLevel) BIND(refresh,IsParametersDirty)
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
EXPORT void SetPatch(const float *g){mixer.publish(g);}
EXPORT void SetBass(int hz,float amount){
    bassTarget.store(BassParams{std::clamp(hz,40,180),std::isfinite(amount)?std::clamp(amount,0.f,1.f):0.f});
}
// Always called by the core control thread, never by the audio callback.
EXPORT int NonzeroInputMask(int virtualStrip){
    if(!started||virtualStrip<0||virtualStrip>2||refresh()<0)return -1;
    int mask=0;
    for(int i=0;i<8;i++){
        float value=0;
        if(getLevel(0,10+virtualStrip*8+i,&value)!=0||!std::isfinite(value)||value<0)return -1;
        if(value>0.f)mask|=1<<i;
    }
    return mask;
}
EXPORT void Disconnect(){
    SetBass(120,0);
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
    char name[64]="Matrix8x8 Plus";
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
    static float x[N][F],y[N][F],g[N*8];
    VBVMR_T_AUDIOBUFFER buf{};
    buf.audiobuffer_nbi=buf.audiobuffer_nbo=N;
    buf.audiobuffer_nbs=F;buf.audiobuffer_sr=48000;
    for(int i=0;i<N;i++){
        buf.audiobuffer_r[i]=x[i];buf.audiobuffer_w[i]=y[i];
        std::fill_n(x[i],F,(i+1)/128.f);
    }
    // All 64 inputs are active at once. Different permutation on each page.
    for(int d=0;d<N;d++)g[d*8+(d+d/8)%8]=1;
    SetPatch(g);mixer.init();
    auto run=[&]{callback(nullptr,VBVMR_CBCOMMAND_BUFFER_OUT,&buf,0);};
    run();
    for(int d=0;d<N;d++)for(int k=0;k<F;k++)
        assert(y[d][k]==x[(d/8)*8+(d+d/8)%8][k]);
    // Send A3 IN5 to two outputs and combine with IN6 on the second.
    std::fill_n(g+16*8,8*8,0.f);
    g[16*8+4]=1;g[17*8+4]=.25f;g[17*8+5]=.5f;
    SetPatch(g);run();
    assert(y[16][0]>x[18][0] && y[16][0]<x[20][0]);
    for(int k=0;k<F;k++){
        for(int d=0;d<N;d++)if(d/8!=2)assert(y[d][k]==x[(d/8)*8+(d+d/8)%8][k]);
        if(k>=480)assert(y[16][k]==x[20][k] && y[17][k]==x[20][k]*.25f+x[21][k]*.5f && y[18][k]==0);
    }
    // Only A3 OUT4 may change. Preserve native LFE and reject midrange.
    std::fill_n(x[19],F,0.f);g[19*8+3]=1;SetPatch(g);mixer.init();
    SetBass(120,.25f);
    auto tone=[&](double hz){
        double power=0;
        for(int j=0;j<24;j++){
            for(int i=0;i<F;i++) x[16][i]=x[17][i]=float(.5*sin(6.283185307179586*hz*(i+j*F)/48000));
            run();
            if(j>=15)for(int i=0;i<F;i++){
                assert(y[16][i]==x[20][i]&&y[17][i]==x[20][i]*.25f+x[21][i]*.5f);
                power+=y[19][i]*y[19][i];
            }
        }
        return sqrt(power/(9*F));
    };
    double bass=tone(60),mid=tone(1000);
    printf("A3 RMS at 60 Hz: %.6f, 1000 Hz: %.6f\n",bass,mid);
    assert(bass>.07&&mid<.0001);
    g[19*8+3]=0;SetPatch(g);assert(tone(60)==0);
    g[19*8+3]=1;SetPatch(g);assert(tone(60)>.07);
    std::fill_n(x[19],F,-1e-8f);run();assert(y[19][F-1]==-1e-8f);
    std::fill_n(x[19],F,.3f);run();assert(y[19][F-1]==.3f);
    SetBass(120,0);run();
    for(int i=0;i<N;i++)buf.audiobuffer_w[i]=x[i];
    run();assert(x[16][0]==21/128.f && x[1][0]==2/128.f);
    puts("DSP OK: all 8 independent BUS matrices, 64 concurrent inputs, fan-out, sums, mute, ramp, in-place");
}
#endif
