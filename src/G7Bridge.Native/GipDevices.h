#pragma once
#include <windows.h>
#include <cfgmgr32.h>
#include <initguid.h>
#include <devpkey.h>
#include <string>
#include <vector>
#include <algorithm>
#include <iterator>

namespace G7Native {
// GIP session identities: 106B on the original dongle, 1004 on the white Trimode's dock
// receiver, 1003 on that controller's USB cable (Windows binds all three as Xbox GIP devices).
constexpr bool IsSessionProduct(uint16_t product) {return product==0x106B || product==0x1004 || product==0x1003;}
struct GipUsbDevice {std::wstring instance,location;};
inline std::vector<GipUsbDevice> ListGipDevices() {
    constexpr ULONG flags=CM_GETIDLIST_FILTER_ENUMERATOR|CM_GETIDLIST_FILTER_PRESENT;
    std::vector<wchar_t> ids;
    // The list can grow between the size and list calls while USB re-enumerates
    // (the 100A -> 106B switch); retry instead of reporting no device.
    for(int attempt=0;;++attempt) {
        ULONG count{};
        if(CM_Get_Device_ID_List_SizeW(&count,L"USB",flags)!=CR_SUCCESS || count<2 || count>1'000'000)return {};
        ids.assign(count,L'\0');
        CONFIGRET result=CM_Get_Device_ID_ListW(L"USB",ids.data(),count,flags);
        if(result==CR_SUCCESS)break;
        if(result!=CR_BUFFER_SMALL || attempt>=4)return {};
    }
    std::vector<GipUsbDevice> result;
    for(const wchar_t* id=ids.data();*id;id+=wcslen(id)+1) {
        constexpr const wchar_t* prefixes[]={L"USB\\VID_3537&PID_106B\\",L"USB\\VID_3537&PID_1004\\",L"USB\\VID_3537&PID_1003\\"};
        if(std::none_of(std::begin(prefixes),std::end(prefixes),[&](const wchar_t* p){return _wcsnicmp(id,p,wcslen(p))==0;}))continue;
        DEVINST node{};if(CM_Locate_DevNodeW(&node,const_cast<wchar_t*>(id),CM_LOCATE_DEVNODE_NORMAL)!=CR_SUCCESS)continue;
        ULONG state{},problem{};
        if(CM_Get_DevNode_Status(&state,&problem,node,0)!=CR_SUCCESS || !(state&DN_STARTED) || problem)continue;
        wchar_t location[2048]{};ULONG bytes=sizeof(location);DEVPROPTYPE type{};
        if(CM_Get_DevNode_PropertyW(node,&DEVPKEY_Device_LocationPaths,&type,reinterpret_cast<PBYTE>(location),&bytes,0)!=CR_SUCCESS || type!=DEVPROP_TYPE_STRING_LIST || !location[0])continue;
        result.push_back({id,location});
    }
    return result;
}
}
