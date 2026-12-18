half4 fragDepth(Varyings i) : SV_Target
{
#if defined(STABBY_DEPTH_CLIPS)
    frag(i);
#endif
    return 0;
}
