using System;
using System.Runtime.InteropServices;

// Core Audio, default multimedia output. Methods follow the native vtable order.
static class OutputVolume {
 [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
 class Enumerator {}
 [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Devices {
  void EnumAudioEndpoints(int flow,int state,out IntPtr collection);
  void GetDefaultAudioEndpoint(int flow,int role,out Device device);
 }
 [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Device {
  void Activate(ref Guid iid,int context,IntPtr options,[MarshalAs(UnmanagedType.Interface)] out Endpoint endpoint);
 }
 [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Endpoint {
  void RegisterControlChangeNotify(IntPtr callback);
  void UnregisterControlChangeNotify(IntPtr callback);
  void GetChannelCount(out uint count);
  void SetMasterVolumeLevel(float db,ref Guid context);
  void SetMasterVolumeLevelScalar(float value,ref Guid context);
  void GetMasterVolumeLevel(out float db);
  void GetMasterVolumeLevelScalar(out float value);
 }
 static Devices devices;
 static Endpoint endpoint;
 public static double Access(double? target){
  Device device=null;
  try {
   if(!target.HasValue || endpoint==null){
    if(devices==null)devices=(Devices)new Enumerator();
    devices.GetDefaultAudioEndpoint(0,1,out device);
    Guid id=typeof(Endpoint).GUID;
    Endpoint current;
    device.Activate(ref id,23,IntPtr.Zero,out current);
    if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
    endpoint=current;
   }
   if(target.HasValue){
    Guid context=Guid.Empty;
    endpoint.SetMasterVolumeLevelScalar((float)target.Value,ref context);
   }
   float level;
   endpoint.GetMasterVolumeLevelScalar(out level);
   return level;
  }catch(COMException){endpoint=null;return -1;}
  finally{if(device!=null)Marshal.ReleaseComObject(device);}
 }
}
