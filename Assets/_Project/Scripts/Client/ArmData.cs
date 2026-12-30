using Unity.Mathematics;

namespace Leviathan.Client
{
    /// <summary>
    /// The skeleton of the player's arms and the ways the hand closes on things. Written by Tools/arms/gendata.py, do not edit.
    /// Joints were measured on the bones of BodyParts3D, (c) The Database Center for Life Science, CC Attribution 4.0 International, for a man of 1.78 m. The hand is MakeHuman's (CC0).
    /// Metres, with the wrist of the resting left arm at zero: x right, y up, z ahead. The right arm is its mirror image.
    /// </summary>
    public static class ArmData
    {
        public static readonly float3 Shoulder = new(0.097072f, 0.531672f, -0.047242f), Elbow = new(0.041102f, 0.252052f, -0.054074f), RadiusHead = new(0.026432f, 0.238288f, -0.049385f), ElbowAxis = new(-0.970016f, 0.203703f, -0.132569f), PronationAxis = new(-0.038488f, -0.982206f, 0.183819f), Along = new(-0.124142f, -0.972844f, 0.195354f), Palm = new(-0.074167f, 0.205424f, 0.975859f), ThumbSide = new(0.984918f, -0.138303f, 0.103969f);
        /// <summary>From the point between the eyes to the middle of the right shoulder joint, standing.</summary>
        public static readonly float3 ShoulderAt = new(0.168f, -0.19f, -0.085f);
        /// <summary>First to last joint and the tip, thumb first, then index to little finger.</summary>
        public static readonly float3[] Joints = { new(-0.028223f, -0.006648f, 0.002555f), new(-0.052747f, -0.010834f, 0.026333f), new(-0.079486f, -0.030972f, 0.049216f), new(-0.09049f, -0.050539f, 0.070012f), new(-0.039089f, -0.076194f, 0.018758f), new(-0.046889f, -0.100403f, 0.032144f), new(-0.052881f, -0.119657f, 0.048581f), new(-0.059401f, -0.138729f, 0.069675f), new(-0.01018f, -0.079773f, 0.016019f), new(-0.010315f, -0.111618f, 0.03668f), new(-0.012428f, -0.135115f, 0.055239f), new(-0.013759f, -0.155883f, 0.076402f), new(0.01191f, -0.075581f, 0.016251f), new(0.017487f, -0.103216f, 0.033955f), new(0.019596f, -0.125088f, 0.050395f), new(0.023489f, -0.145567f, 0.071081f), new(0.033106f, -0.066277f, 0.022157f), new(0.039383f, -0.084386f, 0.035606f), new(0.0427f, -0.096568f, 0.047478f), new(0.04739f, -0.111363f, 0.062994f) };
        /// <summary>The axis each finger bends about, index to little finger. A positive turn closes the hand.</summary>
        public static readonly float3[] Bend = { new(-0.962435f, 0.241548f, -0.123994f), new(-0.996939f, -0.039534f, -0.067447f), new(-0.976092f, -0.215436f, -0.028834f), new(-0.944275f, -0.329149f, -0.002479f) };
        /// <summary>The thumb: spreads about the hand's own length and palm, rolls about its first bone, and bends about the last axis.</summary>
        public static readonly float3 ThumbOut = new(0.124142f, 0.972844f, -0.195354f), ThumbAcross = new(-0.074167f, 0.205424f, 0.975859f), ThumbRoll = new(0.712619f, 0.121626f, -0.690928f), ThumbBend = new(-0.210535f, 0.765116f, 0.608501f), Spread = new(-0.074167f, 0.205424f, 0.975859f);
        /// <summary>How the hand closes on a bar, by the bar's radius. Angles: five for the thumb (across, out, roll, two bends), then spread and three bends for each finger.</summary>
        public static readonly GripShape[] Bars =
        {
            new(0.012f, new(-0.010358f, -0.052154f, 0.047996f), new(-0.893895f, -0.441405f, 0.078186f), new[] { 0.7498f, -0.3552f, 0.6777f, -0.2499f, -0.3452f, 0.1808f, 0.1272f, 0.9326f, 0.5539f, -0.0503f, 0.7191f, 0.9641f, 0.8153f, 0.1416f, 1.0099f, 0.6415f, 0.6847f, 0.0675f, 1.2254f, 0.1385f, 0.2189f }),
            new(0.014f, new(-0.01038f, -0.05111f, 0.04935f), new(-0.893614f, -0.443354f, 0.069933f), new[] { 0.7490f, -0.3636f, 0.6950f, -0.2732f, -0.3497f, 0.1805f, 0.1017f, 0.8886f, 0.5189f, -0.0556f, 0.6857f, 0.9111f, 0.7782f, 0.1414f, 0.9871f, 0.5720f, 0.6429f, 0.0656f, 1.1905f, 0.0925f, 0.1829f }),
            new(0.016f, new(-0.010474f, -0.050424f, 0.051057f), new(-0.893311f, -0.444844f, 0.064107f), new[] { 0.6126f, -0.2914f, 0.6966f, -0.1672f, -0.3499f, 0.1690f, 0.0706f, 0.8467f, 0.4532f, -0.0517f, 0.6414f, 0.8667f, 0.7086f, 0.1311f, 0.9566f, 0.5116f, 0.6055f, 0.0472f, 1.1456f, 0.0610f, 0.1172f }),
            new(0.018f, new(-0.010563f, -0.049494f, 0.052969f), new(-0.89319f, -0.444495f, 0.068082f), new[] { 0.1770f, 0.0021f, 0.6945f, 0.2435f, -0.3444f, 0.1346f, 0.0634f, 0.7644f, 0.3564f, -0.0500f, 0.6128f, 0.8029f, 0.5959f, 0.1217f, 0.9261f, 0.4780f, 0.5120f, 0.0209f, 1.0997f, 0.0601f, 0.0517f }),
            new(0.02f, new(-0.010674f, -0.048813f, 0.054843f), new(-0.892992f, -0.444674f, 0.069494f), new[] { 0.0988f, 0.0607f, 0.6985f, 0.2849f, -0.3496f, 0.1308f, 0.0606f, 0.6876f, 0.3118f, -0.0490f, 0.5791f, 0.7557f, 0.5458f, 0.1016f, 0.8948f, 0.4392f, 0.4652f, 0.0028f, 1.0545f, 0.0567f, 0.0457f }),
            new(0.023f, new(-0.010779f, -0.047387f, 0.057464f), new(-0.893661f, -0.442873f, 0.072346f), new[] { 0.0728f, 0.0301f, 0.6986f, 0.2668f, -0.3496f, 0.1354f, 0.0563f, 0.6475f, 0.2808f, -0.0456f, 0.5322f, 0.7233f, 0.5359f, 0.1006f, 0.8523f, 0.4134f, 0.3918f, 0.0175f, 0.9948f, 0.0563f, 0.0393f }),
            new(0.026f, new(-0.010882f, -0.045869f, 0.060169f), new(-0.89167f, -0.446314f, 0.075684f), new[] { 0.2341f, -0.1289f, 0.5721f, 0.0371f, -0.3487f, 0.1501f, 0.0599f, 0.5937f, 0.2022f, -0.0485f, 0.5064f, 0.6524f, 0.5097f, 0.1209f, 0.8374f, 0.3276f, 0.3214f, 0.0555f, 0.9529f, 0.0500f, -0.0673f })
        };
        /// <summary>An open hand under something broad.</summary>
        public static readonly GripShape[] Cradles =
        {
            new(0.029f, new(-0.010954f, -0.044181f, 0.062742f), new(-0.919869f, -0.388144f, 0.056449f), new[] { 0.0827f, -0.0712f, 0.6623f, 0.0715f, -0.3428f, 0.1532f, 0.1271f, 0.5624f, 0.0456f, -0.0313f, 0.5252f, 0.5945f, 0.4570f, 0.1440f, 0.7892f, 0.3216f, 0.3774f, 0.0323f, 0.8582f, 0.0537f, -0.0793f }),
            new(0.035f, new(-0.010403f, -0.035532f, 0.066599f), new(-0.938495f, -0.342792f, 0.041489f), new[] { -0.0981f, -0.1698f, 0.2903f, -0.0334f, -0.2702f, 0.1971f, 0.3251f, 0.3841f, -0.0052f, -0.0199f, 0.6450f, 0.4142f, 0.3496f, 0.1578f, 0.8694f, 0.1625f, 0.3083f, 0.0872f, 0.8715f, 0.0500f, -0.2519f }),
            new(0.042f, new(-0.01062f, -0.032095f, 0.072552f), new(-0.950109f, -0.310595f, 0.028691f), new[] { -0.1936f, -0.2370f, 0.0822f, -0.0908f, -0.2711f, 0.1990f, 0.3259f, 0.3676f, -0.0668f, 0.0252f, 0.6346f, 0.3038f, 0.2288f, 0.1937f, 0.8080f, 0.1328f, 0.0817f, 0.0987f, 0.7752f, 0.0500f, -0.2487f }),
            new(0.05f, new(-0.011024f, -0.029467f, 0.079516f), new(-0.950034f, -0.310962f, 0.027183f), new[] { -0.2441f, -0.2603f, 0.0803f, -0.0927f, -0.2552f, 0.1993f, 0.2679f, 0.3410f, -0.0786f, 0.0517f, 0.5657f, 0.2719f, 0.1737f, 0.1907f, 0.7284f, 0.1178f, 0.0298f, 0.0765f, 0.6852f, 0.0501f, -0.2537f })
        };
        /// <summary>Thumb, index and middle finger on the knob of a reel.</summary>
        public static readonly GripShape Knob =
            new(0f, new(-0.035917f, -0.074699f, 0.07354f), new(-0.89901f, -0.412733f, -0.1464f), new[] { 0.4978f, 0.6546f, 0.6974f, -0.2492f, -0.3462f, -0.0067f, 0.0767f, 0.6636f, 0.3055f, 0.0254f, 0.3009f, 0.7330f, 0.5825f, 0.0000f, 0.4922f, 0.7427f, 0.4456f, -0.0000f, 0.6170f, 0.7921f, 0.4752f });
        /// <summary>The lower jaw of a fish between thumb and index finger, by half its thickness there. At is the middle of the jaw 16 mm below its tip, Way runs from the fingers through the jaw to the thumb, and Up along the jaw to its tip.</summary>
        public static readonly GripShape[] Jaws =
        {
            new(0.0035f, new(-0.038353f, -0.05492f, 0.078563f), new(-0.902103f, 0.32991f, -0.278154f), new[] { 0.0619f, 0.4708f, -0.0502f, 0.0567f, -0.0480f, -0.1991f, 1.5242f, 0.2009f, -0.1742f, 0.1999f, 1.1812f, 0.3660f, 0.1264f, -0.0000f, 1.0631f, 0.5265f, 0.3159f, -0.0000f, 1.0275f, 0.6081f, 0.3649f }, new(0.225385f, -0.189456f, -0.955671f)),
            new(0.005f, new(-0.039711f, -0.057916f, 0.079632f), new(-0.919278f, 0.278438f, -0.278209f), new[] { 0.0820f, 0.4631f, -0.0393f, 0.0363f, -0.0870f, -0.1999f, 1.5457f, 0.1808f, -0.1869f, 0.1999f, 1.1838f, 0.3696f, 0.1179f, -0.0000f, 1.0619f, 0.5276f, 0.3166f, -0.0000f, 1.0269f, 0.6095f, 0.3657f }, new(0.233534f, -0.183136f, -0.954947f)),
            new(0.0065f, new(-0.04064f, -0.059919f, 0.082327f), new(-0.9302f, 0.245195f, -0.273143f), new[] { 0.0920f, 0.4609f, -0.0434f, 0.0202f, -0.1253f, -0.1999f, 1.5486f, 0.1488f, -0.2105f, 0.1999f, 1.1707f, 0.3612f, 0.1040f, -0.0000f, 1.0598f, 0.5294f, 0.3176f, -0.0000f, 1.0260f, 0.6119f, 0.3671f }, new(0.233946f, -0.177369f, -0.955934f)),
            new(0.008f, new(-0.04103f, -0.061426f, 0.083836f), new(-0.947274f, 0.198067f, -0.251877f), new[] { 0.1177f, 0.4484f, -0.0493f, -0.0052f, -0.1658f, -0.2000f, 1.5496f, 0.1153f, -0.2307f, 0.2000f, 1.1567f, 0.3484f, 0.1005f, -0.0000f, 1.0553f, 0.5343f, 0.3206f, -0.0000f, 1.0239f, 0.6173f, 0.3704f }, new(0.220797f, -0.166173f, -0.961059f)),
            new(0.0095f, new(-0.040994f, -0.062111f, 0.084838f), new(-0.966473f, 0.151037f, -0.207648f), new[] { 0.1316f, 0.4443f, -0.0582f, -0.0242f, -0.2382f, -0.2000f, 1.5500f, 0.1084f, -0.2349f, 0.2000f, 1.1399f, 0.3576f, 0.1205f, -0.0000f, 1.0447f, 0.5493f, 0.3296f, -0.0000f, 1.0193f, 0.6313f, 0.3788f }, new(0.184725f, -0.152705f, -0.970854f)),
            new(0.011f, new(-0.040863f, -0.063865f, 0.084999f), new(-0.972638f, 0.084663f, -0.216351f), new[] { 0.1732f, 0.3455f, -0.0306f, 0.0386f, -0.2403f, -0.2000f, 1.4992f, 0.1709f, -0.1975f, 0.1990f, 0.9698f, 0.5269f, 0.2966f, -0.0000f, 0.9687f, 0.7306f, 0.4384f, -0.0000f, 0.9838f, 0.8194f, 0.4916f }, new(0.202683f, -0.145952f, -0.968306f))
        };
        /// <summary>Behind the drift reel, the thumb on the line of the spool. At lies on the rod's axis, SpoolBehind metres behind the spool's. Up is the side where the reel sits.</summary>
        public static readonly GripShape Spool =
            new(0.014f, new(-0.012765f, -0.061746f, 0.061902f), new(-0.792659f, -0.551478f, 0.25993f), new[] { 0.1587f, -0.1341f, 0.5293f, -0.2129f, -0.2563f, -0.1879f, 1.2132f, 0.9097f, 0.7194f, 0.0144f, 0.4068f, 0.6878f, 0.5610f, 0.0035f, 0.7038f, 0.6582f, 0.4260f, -0.0225f, 0.9517f, 0.3535f, 0.0639f }, new(-0.604095f, 0.652949f, -0.456867f)); public const float SpoolBehind = 0.06698f;
        /// <summary>The thumb's five angles when it presses the spool hard, when it is lifted off, and on the lever that lets the spool go.</summary>
        public static readonly float[] ThumbPress = new[] { 0.2309f, -0.1215f, 0.5550f, -0.1945f, -0.4500f }, ThumbLift = new[] { 0.0955f, -0.1571f, 0.5544f, -0.2052f, -0.4500f }, ThumbLever = new[] { -0.5595f, -0.5500f, 0.8000f, 0.9721f, -0.3163f };
    }

    /// <summary>One way to hold something: where its middle lies from the wrist, which way it runs through the hand, and the angles of the 21 finger joints.</summary>
    public sealed class GripShape
    {
        public readonly float Radius; public readonly float3 At, Way, /** For a grip that can't turn round what it holds: the thing's upper side. */ Up; public readonly float[] Fingers;
        public GripShape(float radius, float3 at, float3 way, float[] fingers, float3 up = default) { Radius = radius; At = at; Way = way; Fingers = fingers; Up = up; }
    }
}
