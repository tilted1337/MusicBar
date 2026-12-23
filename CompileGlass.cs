using System;
using System.IO;
using System.Runtime.InteropServices;
class CompileGlass {
 [DllImport("d3dcompiler_47.dll")]
 static extern int D3DCompile(byte[] data,IntPtr size,string file,IntPtr macros,IntPtr include,string entry,string profile,uint flags,uint flags2,out IntPtr code,out IntPtr messages);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Access(IntPtr self);
 static IntPtr Get(IntPtr blob,int slot){
  var method=Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob),slot*IntPtr.Size);
  return ((Access)Marshal.GetDelegateForFunctionPointer(method,typeof(Access)))(blob);
 }
 static int Main(){
  var src=File.ReadAllBytes("Glass.hlsl");
  IntPtr blob,errors;
  int result=D3DCompile(src,(IntPtr)src.Length,"Glass.hlsl",IntPtr.Zero,IntPtr.Zero,"main","ps_2_0",0,0,out blob,out errors);
  if(errors!=IntPtr.Zero)Console.WriteLine(Marshal.PtrToStringAnsi(Get(errors,3)));
  if(result<0)return 1;
  byte[] bytes=new byte[Get(blob,4).ToInt32()];
  Marshal.Copy(Get(blob,3),bytes,0,bytes.Length);
  File.WriteAllBytes("Glass.ps",bytes);
  return 0;
 }
}
