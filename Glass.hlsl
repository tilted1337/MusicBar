// Liquid Glass by Dominaants https://www.shadertoy.com/view/3cdXDX
// HLSL adaptation via https://github.com/alexandrius/liquid-glass-rn-skia/blob/main/App.js
// The WPF input alpha supplies the exact silhouette including the docked top.
// Bilinear taps approximate the original box filter within the ps_2_0 budget.
sampler2D scene : register(s0);
float4 shape : register(c0);
float4 main(float2 uv:TEXCOORD) : COLOR {
 float2 centered=uv-.5;
 // Match the WPF corner radii in device-independent units on all four sides.
 float radius=lerp(shape.w,shape.z,step(0,centered.y));
 float2 q=(abs(centered)-.5)*shape.xy+radius;
 float inside=radius-length(max(q,0))-min(max(q.x,q.y),0);
 float edge=saturate(1-inside*.115);
 float2 p=.5+centered*(.98-.31*edge*edge);
 float2 stepUV=1.6/shape.xy;
 float3 blur=tex2D(scene,p+stepUV).rgb+tex2D(scene,p-stepUV).rgb;
 stepUV.y=-stepUV.y;
 blur+=tex2D(scene,p+stepUV).rgb+tex2D(scene,p-stepUV).rgb;
 float mask=tex2D(scene,uv).a;
 float gloss=.065+.05*centered.y+.085*edge*edge;
 float3 lit=blur*.0975+float3(.025,.037,.052)+gloss;
 return float4(lit*mask,mask);
}
