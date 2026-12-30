"""Writes ArmData.cs: the measured skeleton and the grips, in metres, for a left arm hanging in the scan's own pose."""
from hold3 import *; from hand2 import HJ as _HJ, PT, AX as HAX, CH, td, TA, SA, SB, SR, K0; import hand2
OUT=''+__import__('os').path.dirname(__import__('os').path.abspath(__file__))+'/../../Assets/_Project/Scripts/Client/ArmData.cs'
C0=Wr*S0; m=lambda P:R_@(np.asarray(P)-K0)            # hand's frame -> rest frame about the wrist
s=lambda P:(np.asarray(P)-Wr)*S0
f=lambda v:'new('+', '.join(('%.6f'%x).rstrip('0').rstrip('.')+'f' for x in v)+')'
G5=pickle.load(open('grips5.pkl','rb')); L=[]
def grip(nm,k): o,q,*_=G5[k]; return f"            new({k[1] if len(k)>1 else 0}f, {f(m(o['p']))}, {f(R_@nrm(o['a']))}, new[] {{ "+', '.join('%.4ff'%x for j in (1,2,3,4,5) for x in q[j])+" })"
bars=[k for k in G5 if k[0]=='bar']; bars.sort(key=lambda k:k[1]); cr=sorted([k for k in G5 if k[0]=='cradle' and k[1]>=.029],key=lambda k:k[1])
rows=[]; 
for k in range(2,6): rows.append((HAX[k],N if False else hand2.N))
txt=f'''using Unity.Mathematics;

namespace Leviathan.Client
{{
    /// <summary>
    /// The skeleton of the player's arms and the ways the hand closes on things. Written by Tools/arms/gendata.py, do not edit.
    /// Joints were measured on the bones of BodyParts3D, (c) The Database Center for Life Science, CC Attribution 4.0 International, for a man of 1.78 m. The hand is MakeHuman's (CC0).
    /// Metres, with the wrist of the resting left arm at zero: x right, y up, z ahead. The right arm is its mirror image.
    /// </summary>
    public static class ArmData
    {{
        public static readonly float3 Shoulder = {f(s(S))}, Elbow = {f(s(E))}, RadiusHead = {f(s(RH))}, ElbowAxis = {f(nrm(EA))}, PronationAxis = {f(nrm(PA))}, Along = {f(nrm(h0))}, Palm = {f(nrm(n0))}, ThumbSide = {f(nrm(np.cross(n0,nrm(Wr-E))))};
        /// <summary>From the point between the eyes to the middle of the right shoulder joint, standing.</summary>
        public static readonly float3 ShoulderAt = {f(SH)};
        /// <summary>First to last joint and the tip, thumb first, then index to little finger.</summary>
        public static readonly float3[] Joints = {{ {', '.join(f(m(p)) for k in range(1,6) for p in PT[k])} }};
        /// <summary>The axis each finger bends about, index to little finger. A positive turn closes the hand.</summary>
        public static readonly float3[] Bend = {{ {', '.join(f(R_@HAX[k]) for k in range(2,6))} }};
        /// <summary>The thumb: spreads about the hand's own length and palm, rolls about its first bone, and bends about the last axis.</summary>
        public static readonly float3 ThumbOut = {f(R_@hand2.H_*-SB)}, ThumbAcross = {f(R_@hand2.N*SA)}, ThumbRoll = {f(R_@td[0]*SR)}, ThumbBend = {f(R_@TA)}, Spread = {f(R_@hand2.N)};
        /// <summary>How the hand closes on a bar, by the bar's radius. Angles: five for the thumb (across, out, roll, two bends), then spread and three bends for each finger.</summary>
        public static readonly GripShape[] Bars =
        {{
{(","+chr(10)).join(grip('b',k) for k in bars)}
        }};
        /// <summary>An open hand under something broad.</summary>
        public static readonly GripShape[] Cradles =
        {{
{(","+chr(10)).join(grip('c',k) for k in cr)}
        }};
        /// <summary>Thumb, index and middle finger on the knob of a reel.</summary>
        public static readonly GripShape Knob =
{grip('k',('knob',))};
    }}

    /// <summary>One way to hold something: where its middle lies from the wrist, which way it runs through the hand, and the angles of the 21 finger joints.</summary>
    public sealed class GripShape
    {{
        public readonly float Radius; public readonly float3 At, Way; public readonly float[] Fingers;
        public GripShape(float radius, float3 at, float3 way, float[] fingers) {{ Radius = radius; At = at; Way = way; Fingers = fingers; }}
    }}
}}
'''
open(OUT,'w').write(txt)
