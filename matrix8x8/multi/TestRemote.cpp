// Isolated integration-test double for the Voicemeeter OUT device. Never shipped.
#include <windows.h>
#include <atomic>
#include <thread>
#include "../../VoicemeeterRemote.h"
namespace {
    std::thread source;
    std::atomic<bool> on{false};
    T_VBVMR_VBAUDIOCALLBACK render=nullptr;
    void pump(){
        VBVMR_T_AUDIOBUFFER b{};
        static float x[64][512]{},y[64][512]{};
        b.audiobuffer_sr=48000;b.audiobuffer_nbs=512;b.audiobuffer_nbi=b.audiobuffer_nbo=64;
        for(int i=0;i<64;i++){
            b.audiobuffer_r[i]=x[i];b.audiobuffer_w[i]=y[i];
            for(int k=0;k<512;++k)x[i][k]=(i+1)*0.001f;
        }
        while(on){render(nullptr,VBVMR_CBCOMMAND_BUFFER_OUT,&b,1);Sleep(10);}
    }
}
#define API extern "C" long __stdcall
API VBVMR_Login(){
    wchar_t dir[1024]={};
    GetEnvironmentVariableW(L"MATRIX_TEST_DIR",dir,960);
    wcscat_s(dir,L"\\not-ready");
    return GetFileAttributesW(dir)==INVALID_FILE_ATTRIBUTES?0:1;
}
API VBVMR_Logout(){return 0;}
API VBVMR_GetVoicemeeterType(long *t){*t=3;return 0;}
API VBVMR_AudioCallbackRegister(long mode,T_VBVMR_VBAUDIOCALLBACK cb,void*,char*){
    if(mode!=VBVMR_AUDIOCALLBACK_OUT||render)return -1;
    render=cb;return 0;
}
API VBVMR_AudioCallbackStart(){on=true;source=std::thread(pump);return 0;}
API VBVMR_AudioCallbackStop(){on=false;if(source.joinable())source.join();return 0;}
API VBVMR_AudioCallbackUnregister(){render=nullptr;return 0;}
#pragma comment(linker,"/export:VBVMR_Login")
#pragma comment(linker,"/export:VBVMR_Logout")
#pragma comment(linker,"/export:VBVMR_GetVoicemeeterType")
#pragma comment(linker,"/export:VBVMR_AudioCallbackRegister")
#pragma comment(linker,"/export:VBVMR_AudioCallbackStart")
#pragma comment(linker,"/export:VBVMR_AudioCallbackStop")
#pragma comment(linker,"/export:VBVMR_AudioCallbackUnregister")

// Tests supply a virtual VAIO active mask. No installed audio device is touched.
#include <cstdio>
API VBVMR_IsParametersDirty(){return 0;}
API VBVMR_GetLevel(long mode,long ch,float* value){
    static int mask=0;
    if(mode!=0||ch<10||ch>33)return -4;
    if(ch==10){
        wchar_t dir[1024]={};
        GetEnvironmentVariableW(L"MATRIX_TEST_DIR",dir,960);
        wcscat_s(dir,L"\\mask.txt");
        FILE* fp=nullptr;mask=0;
        if(!_wfopen_s(&fp,dir,L"r")){fscanf_s(fp,"%d",&mask);fclose(fp);}
    }
    if(mask<0)return -3;
    // Flag 256 simulates extremely low but nonzero digital content.
    *value=ch<18&&(mask&(1<<(ch-10)))?((mask&256)?1e-8f:.1f):0.f;
    return 0;
}
#pragma comment(linker,"/export:VBVMR_GetLevel")
#pragma comment(linker,"/export:VBVMR_IsParametersDirty")
