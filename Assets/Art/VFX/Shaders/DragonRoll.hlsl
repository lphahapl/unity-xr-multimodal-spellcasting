// 龙火用独立的三维弯曲焰片。每帧从时间重建，因此停帧复放和双眼的形状一致。
#ifndef DRAGON_ROLL_INCLUDED
#define DRAGON_ROLL_INCLUDED
void DragonVertex(float u, float v, float id, inout OutData o)
{
    float fade=saturate(_Release);
    // 停喷后轴芯被截断，原有火团减速而非冻结；升力仍作用于世界上方。
    float after=.34*fade*(1.-fade*.42);
    float t=_Flow.x-.34*fade+after;
    float d=_Flow.z;
    float pulse=_Flow.w;
    float hit=saturate(pulse*2.12);
    float kick=smoothstep(.48,.98,pulse);
    float seed=frac(id*.618034+.163);
    float rnd=frac((id+7.1)*(id+2.2)*.153);
    float x=u*2-1;
    float2 xy=0;
    float z=0, lift=0, weight=1, heat=0, twist=0, kind=0, life=0;
    float a=id*2.4;
    float3 up=_RiseOS.xyz;
    if(id<4)
    {
        // 射流的高压轴芯。上游窄而快，下游被起伏不一的大团遮盖。
        float p=u;
        float wave=14*p-t*22+1.9*sin(4*p-7*t)+id;
        float swell=smoothstep(.0,.45,p)*(1-.36*smoothstep(.65,1,p));
        float width=.022+swell*(.163+.055*seed+.047*sin(wave));
        a+=.65*sin(4*p-t*4.2+id);
        float2 dir=float2(cos(a),sin(a));
        xy=dir*width*v + swell*float2(.034*sin(wave*.64),.028+.049*sin(wave*.63+id));
        z=p*d;
        weight=smoothstep(0,.065,u)*(1-smoothstep(.86,.999,u)*(1-hit*.8));
        weight*=1-smoothstep(.0,.30,fade);
        weight*=smoothstep(-.16,.03,u-fade*4.);
        heat=.23-.118*swell+.10*sin(wave*.57);
        twist=sin(wave)*.31;
    }
    else if(id<22)
    {
        // 焰团从喷口错峰出发，前端减速，外圈仍在卷动。每次重生都更换滚转轴。
        kind=1;
        float clock=t*(1.43+.52*rnd)+seed;
        float p=frac(clock);
        float turn=frac(floor(clock)*.381966+seed);
        float advect=p*(1.94-.94*p);
        float roll=p*(3.85+1.4*turn);
        float r0=lerp(.55,1.0,rnd)*smoothstep(.02,.45,advect);
        float grow=r0*(.95+.15*sin(5*p+turn*6.28))*(1.-.28*smoothstep(.58,1,p));
        float phase=roll + .18*sin(2*roll+id);
        float radial=.03+(.12+.08*turn)*(1-cos(phase))*.57;
        a+=turn*6.28+.3*sin(phase);
        float2 dir=float2(cos(a),sin(a));
        float2 side=float2(-dir.y,dir.x);
        float bend=phase + x*.78;
        float radius=radial + .239*v + .074*x*x + .058*sin(bend);
        float ext=advect*(.87+.105*turn);
        z=ext*d+grow*(x*(.287+.094*seed)+.087*sin(bend)+v*.074*cos(bend));
        xy=grow*(dir*radius+side*(.12*sin(bend)+.116*v+.17*x+.064*x*v));
        lift=(.06+.13*rnd)*p*p + .24*fade*fade;
        weight=smoothstep(.025,.22,p)*(1-smoothstep(.63,1,p))*(.78+.30*turn);
        weight*=smoothstep(.0,.37,ext-.83*fade)*step(after*(1.43+.52*rnd),p);
        heat=.106+.10*turn-.265*p;
        twist=roll*.83;
        life=p;
    }
    else if(id<34)
    {
        // 火流撞击后首先贴面径向展开，再向喷口一侧折返。外缘滞后并逐股脱落。
        kind=2;
        float clock=t*(1.63+.88*seed)+rnd;
        float p=frac(clock);
        float variation=frac(floor(clock)*.381966+rnd);
        float roll=p*(3.72+.9*variation);
        a+=.41*sin(roll)+.54*variation;
        float2 dir=float2(cos(a),sin(a));
        float2 side=float2(-dir.y,dir.x);
        float f=saturate(p+.24*x);
        float grow=.85+.24*seed+.21*kick;
        float r=(.038+.31*f+.09*sin(f*3.8)) * grow;
        xy=dir*(r+.08*x)+side*(v*(.138+.09*seed)+.087*sin(roll+x));
        z=d-.026-.32*f*f*(.48+.67*seed)-.084*(1.-cos(f*5.4))+.047*v;
        lift=.135*p*p + .32*fade*fade;
        weight=hit*(.75+kick*.30)*smoothstep(.01,.18,p)*(1-smoothstep(.54,.97,p));
        // 只允许断流前产生的焰团继续翻转。
        weight*=step(after*(1.63+.88*seed),p);
        heat=.225-.38*p+.085*kick;
        life=p;
        twist=roll;
    }
    else if(id<38)
    {
        kind=3;
        float2 dir=float2(cos(a),sin(a)), side=float2(-dir.y,dir.x);
        xy=(dir*x+side*v)*(.22+.18*kick+.068*seed);
        z=d-.038-.11*x*x-.079*v*v;
        lift=fade*.18;
        weight=hit*(.34+kick*.54)*(1.-smoothstep(.0,.30,fade));
        heat=.24+kick*.168;
        twist=t*3.3;
    }
    else
    {
        // 短促火星沿余速抛出，离开起点后减速，切断时不再重生。
        kind=4;
        float p=frac(t*(1.65+1.63*seed)+rnd);
        float q=p*(1.86-.86*p);
        float ds=(1-u)*(.014+.078*seed);
        float2 dir=float2(cos(a),sin(a));
        float2 side=float2(-dir.y,dir.x);
        float scatter=hit*(.35+.65*rnd);
        float r=.038+q*(.14+.42*scatter)-ds*.46;
        xy=dir*r+side*v*(.0028+.0031*rnd)*(1-.92*abs(x));
        z=lerp(q*d-ds,d-.034-q*(.075+.43*seed)+ds*.6,hit);
        lift=.26*p*p+.13*fade;
        weight=sin(PI*p)*smoothstep(.0,.21,p-after*(1.65+1.63*seed))*(.59+.82*kick);
    }
    float proximity=smoothstep(.09,.66,d);
    float3 pos=float3(xy,z) + up*lift;
    // 只拓宽喷流中段的热芯和卷焰。喷口、贴面撞焰和火星仍用各自原来的尺度。
    float along=saturate(z/max(.001,d));
    float body=(id<22 ? 1. : 0.)*smoothstep(.04,.31,along)*(1.-smoothstep(.68,.965,along));
    body*=smoothstep(.38,.86,d)*(1.-smoothstep(.0,.24,fade));
    pos.xy*=proximity*(1.+.27*body);
    // 前沿先冲出，再减速。首次命中有回执时，亮点不迟于命中。
    float arrival=(1.-pow(saturate(1.-t*5.7),2.));
    weight*=smoothstep(-.055,.07,d*max(arrival,hit)-pos.z+.07);
    weight*=smoothstep(.0,.14,pos.z);
    if(kind==1) weight*=1-smoothstep(d-.09,d+.075,pos.z);
    pos.z=clamp(pos.z,0.,d);
    weight*=smoothstep(.09,.38,d)*(1-smoothstep(.18+.33*rnd,.99,fade));
    float3 world=TransformObjectToWorld(pos);
    o.position=TransformWorldToHClip(world);
    weight*=smoothstep(.23,.62,distance(world,GetCameraPositionWS()));
    // 沿喷射轴观察时多层叠在准心处。中心让出视线，保留边缘翻卷和目标上的反馈。
    float axial=dot(TransformObjectToWorldDir(float3(0,0,1)), -GetWorldSpaceNormalizeViewDir(world));
    float attenuation=kind<.5 ? .84 : (kind<1.5 ? .68 : (kind<3.5 ? .39 : .05));
    float onAxis=smoothstep(.82,.99,axial);
    weight*=(1.-attenuation*onAxis)*(1.-.21*body*onAxis);
    o.uv=float4(x,v,seed,t);
    o.glow=half2(weight,kind);
    // 以半径改变旋转角。直接线性混合旋转前后的坐标会在半圈处把外焰挤成同心硬环。
    if(kind>=1 && kind<=2) twist*=1.-.58*saturate(x*x+v*v);
    o.gas=half4(heat,life,cos(twist),sin(twist));
}

half Cloud(float2 p)
{
    return sqrt(SAMPLE_TEXTURE2D(_FlowNoise,sampler_FlowNoise,p).r);
}

half4 DragonFragment(OutData i)
{
    float2 st=i.uv.xy;
    float seed=i.uv.z;
    float t=i.uv.w;
    half kind=i.glow.y;
    half fade=_Release;
    UNITY_BRANCH if(kind>3.5h)
    {
        half k=i.glow.x*(1-abs(st.y))*(1-fade);
        return half4(half3(2.12,1.07,.27)*k,k);
    }
    float2 q;
    half centre;
    if(kind<.5h)
    {
        // 弯曲的热芯只负责连接，外焰没有贯穿全长的匀速 UV。
        q=float2(.63*st.x-t*(1.38+.18*seed),.105*st.y+seed+.085*t);
        centre=1-abs(st.y);
    }
    else
    {
        half r2=dot(st,st);
        float2 rotated=float2(dot(st,i.gas.zw),dot(st,float2(-i.gas.w,i.gas.z)));
        float2 swirl=rotated + .035*st.yx;
        q=float2(.235,.230)*swirl+float2(seed*3.9,seed*1.64-t*.125);
        centre=1-r2;
    }
    // 两个不同尺度扰动热层，火焰表面随当地气团滚转，边缘比中心冷得快。
    half n1=Cloud(q);
    half n2=Cloud(q.yx*1.38+float2(.047*t,-.054*t)+.19);
    half2 warp=half2(n1-.5h,n2-.5h);
    half f=Cloud(q*2.23+warp*.235+float2(.07*t,.04*t));
    half ridge=Cloud(q*5.90+warp*.48+f*.076);
    half density=dot(half4(n1,n2,f,ridge),half4(.27,.25,.31,.17));
    half cooling=fade*(.17+.15*seed);
    half gas=centre-.095h+3.0h*(density-.50h)-cooling*1.76h;
    half alpha=smoothstep(-.09h,.58h,gas)*smoothstep(-.02h,.39h,centre)*i.glow.x;
    // 掠过镜头的曲面压成数像素时衰减，去掉薄片硬边和高速闪线。
    float2 rate=fwidth(st);
    alpha*=1.-smoothstep(.036,.174,max(rate.x,rate.y));
    half temp=saturate(.45h+i.gas.x+2.28h*(density-.5h)+.32h*(centre-.53h)-cooling);
    half3 color=lerp(half3(.029,.004,.003),half3(.48,.018,.001),smoothstep(.04h,.38h,temp));
    color=lerp(color,half3(1.58,.19,.003),smoothstep(.34h,.64h,temp));
    color=lerp(color,half3(2.0,1.04,.097),smoothstep(.62h,.88h,temp));
    color=lerp(color,half3(2.12,1.62,.65),smoothstep(.85h,1.h,temp));
    alpha=saturate(alpha*(.50h+.345h*temp));
    return half4(color*alpha,alpha*.94h);
}
#endif
