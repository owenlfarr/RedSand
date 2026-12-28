Shader "RedSand/SurveyOrbit"
{
 Properties { _MainTex ("UI",2D)="white"{} _Travel("Orbit",Float)=0 }
 SubShader {
 Tags { "Queue"="Transparent" "RenderType"="Transparent" }
 Cull Off ZWrite Off ZTest Always
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 struct vertex {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
 struct vary {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
 vary vert(vertex v){vary o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o;}
 float _Travel;
 float hash(float2 p){float3 a=frac(p.xyx*float3(.1031,.1030,.0973));a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);}
 float terrain(float2 p){
 float2 a=floor(p),q=frac(p);q=q*q*(3-2*q);
 return lerp(lerp(hash(a),hash(a+float2(1,0)),q.x),lerp(hash(a+float2(0,1)),hash(a+1),q.x),q.y);}
 float4 frag(vary i):SV_Target{
 float2 p=(i.uv-.5)*float2(_ScreenParams.x/_ScreenParams.y,1);
 float2 star=p*495;
 float3 c=float3(.005,.006,.011)+pow(hash(floor(star)),220)*.76*(1-smoothstep(.1,.51,length(frac(star)-.5)));
 float t=_Travel;
 float2 d=(p-float2(0,.073))/(.18+1.23*exp(-4.4*t));
 float r=length(d);float3 sun=normalize(float3(-.83,.46,-.25));
 if(r<1){
 float3 n=float3(d,sqrt(saturate(1-r*r)));
 float2 uv=float2(atan2(n.x,n.z)+.17*t,asin(clamp(n.y,-1,1)))*4;
 float q=0,w=.52;
 for(int k=0;k<7;k++){q+=terrain(uv)*w;uv=mul(float2x2(1.75,1.1,-1.1,1.75),uv)+3.71;w*=.51;}
 float3 land=lerp(float3(.19,.048,.02),float3(.92,.48,.23),smoothstep(.24,.81,q));
 land+=.35*smoothstep(.66,.79,q);
 c=land*(.034+1.36*max(0,dot(n,sun)))+float3(.028,.015,.019)*(1-n.z);}
 c+=float3(1,.35,.12)*exp(-abs(r-1)*53)*saturate(dot(float3(d,0),sun)+.2);
 return float4(c,1);}
 ENDCG
 }
 }
}
