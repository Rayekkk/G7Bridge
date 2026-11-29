#pragma once
#include <cstdint>
#include <span>

namespace G7Native {
inline bool IsSessionPayload(std::span<const uint8_t> data) {
    return (data.size()==1 || data.size()==2) && data[0]==0xF2 && (data.size()==1 || data[1]==0);
}
inline bool IsVendorTelemetry(uint32_t messageClass,uint8_t id,std::span<const uint8_t> data) {
    // Observed on Windows: wire message 0x10 arrives as Command/class 0, ID 0x10.
    return messageClass==0 && id==0x10 && data.size()==60 && data[0]==0xE0;
}
// Answers on the same message: 05 = config read, 0A/0C = firmware/active-profile query.
inline bool IsVendorAnswer(uint32_t messageClass,uint8_t id,std::span<const uint8_t> data) {
    return messageClass==0 && id==0x10 && data.size()==60 && (data[0]==0x05 || data[0]==0x0A || data[0]==0x0C);
}
inline bool IsLevel(uint8_t value) {return value==0 || value==25 || value==50 || value==75 || value==100;}
// Only the controller settings Nexus itself changes, with Nexus's own values (g7ctl PROTOCOL.md):
// unknown query selectors re-enumerate the controller and other writes persist in its memory.
inline bool IsConfigPayload(std::span<const uint8_t> data) {
    if(data.size()==1)return data[0]==0x09 || data[0]==0x0B;
    if(data.size()==5) {
        const bool bank=(data[1]>=1 && data[1]<=5) || data[1]==0x20;   // 5 = the shared Shift layer
        const unsigned end=((data[2]<<8)|data[3])+data[4];
        return data[0]==0x04 && bank && data[4]>=1 && data[4]<=0x37 && end<=0x200;
    }
    if(data.size()!=60 || data[0]!=0x03 || data[4]!=1)return false;
    for(size_t i=6;i<data.size();++i)if(data[i])return false;
    const uint8_t bank=data[1],page=data[2],address=data[3],value=data[5];
    // The profile's grip vibration and report rate. 1000 Hz (2) is left to Nexus: it changes the
    // receiver's USB identity and gives the bridge nothing, since telemetry stays at about 62 Hz.
    if(bank>=1 && bank<=4 && page==0)
        return ((address==0x20 || address==0x21) && IsLevel(value)) || (address==0x30 && value<=1);
    // The dock: light (F8 = light setting in use, always 1 as Nexus writes it), wake on lift, sleep minutes.
    if(bank==0x20 && page==1)
        return (address==0xF9 && IsLevel(value)) || (address==0xF8 && value==1) || (address==0xF6 && value<=1) ||
            (address==0xF7 && (value==5 || value==10 || value==20));
    return false;
}
inline bool CanBindVendor(uint32_t physicalRoots,bool selectionPresent,uint32_t providers) {
    return physicalRoots==1 && selectionPresent && providers==1;
}
}
