/* Copyright (c) 2006-2011 Skype Limited. 
   Copyright (c) 2007-2008 CSIRO
   Copyright (c) 2007-2011 Xiph.Org Foundation
   Ported to C# by Logan Stromberg

   Redistribution and use in source and binary forms, with or without
   modification, are permitted provided that the following conditions
   are met:

   - Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.

   - Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in the
   documentation and/or other materials provided with the distribution.

   - Neither the name of Internet Society, IETF or IETF Trust, nor the
   names of specific contributors, may be used to endorse or promote
   products derived from this software without specific prior written
   permission.

   THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
   ``AS IS'' AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
   LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
   A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER
   OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL,
   EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
   PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR
   PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF
   LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING
   NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
   SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

namespace Concentus.Common
{
    using Concentus.Celt;
    using Concentus.Common.CPlusPlus;
    using System;
    using System.Diagnostics;
    using System.Runtime.CompilerServices;

    internal static class Inlines
    {
#if NET35
        private const MethodImplOptions INLINE_ATTR = MethodImplOptions.PreserveSig;
#else
        private const MethodImplOptions INLINE_ATTR = MethodImplOptions.AggressiveInlining;
#endif

        [Conditional("DEBUG")]
        public static void OpusAssert(bool condition, string message = "Unknown error")
        {
#if DEBUG_MACROS
            if (!condition) throw new ArithmeticException("Debug macro failed validation");
#endif
            Debug.Assert(condition, message);
        }

#region CELT

        // CELT-SPECIFIC INLINES

        //        /** Multiply a 16-bit signed value by a 16-bit unsigned value. The result is a 32-bit signed value */
        //#define MULT16_16SU(a,b) ((opus_val32)(opus_val16)(a)*(opus_val32)(opus_uint16)(b))
        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16SU(int a, int b)
        {
            return ((int)(short)(a) * (int)(ushort)(b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_32_Q16(int a, int b)
        {
            return ADD32(MULT16_16((a), SHR((b), 16)), SHR(MULT16_16SU((a), ((b) & 0x0000ffff)), 16));
        }

        //        /** 16x32 multiplication, followed by a 15-bit shift right. Results fits in 32 bits */
        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_32_Q15(short a, int b)
        {
            return ((a * (b >> 16)) << 1) + ((a * (b & 0xFFFF)) >> 15);
            //return ADD32(SHL(MULT16_16((a), SHR((b), 16)), 1), SHR(MULT16_16SU((a), (ushort)((b) & 0x0000ffff)), 15));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_32_Q15(int a, int b)
        {
            return ((a * (b >> 16)) << 1) + ((a * (b & 0xFFFF)) >> 15);
            //return ADD32(SHL(MULT16_16((a), SHR((b), 16)), 1), SHR(MULT16_16SU((a), (uint)((b) & 0x0000ffff)), 15));
        }

        //        /** 32x32 multiplication, followed by a 31-bit shift right. Results fits in 32 bits */
        //#define MULT32_32_Q31(a,b) ADD32(ADD32(SHL(MULT16_16(SHR((a),16),SHR((b),16)),1), SHR(MULT16_16SU(SHR((a),16),((b)&0x0000ffff)),15)), SHR(MULT16_16SU(SHR((b),16),((a)&0x0000ffff)),15))
        [MethodImpl(INLINE_ATTR)]
        public static int MULT32_32_Q31(int a, int b)
        {
            return ADD32(ADD32(SHL(MULT16_16(SHR((a), 16), SHR((b), 16)), 1), SHR(MULT16_16SU(SHR((a), 16), ((b) & 0x0000ffff)), 15)), SHR(MULT16_16SU(SHR((b), 16), ((a) & 0x0000ffff)), 15));
        }

        //        /** Negate a 16-bit value */
        [MethodImpl(INLINE_ATTR)]
        public static short NEG16(short x)
        {
            return (short)(0 - x);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int NEG16(int x)
        {
            return 0 - x;
        }

        //        /** Negate a 32-bit value */
        [MethodImpl(INLINE_ATTR)]
        public static int NEG32(int x)
        {
            return 0 - x;
        }

        //        /** Change a 32-bit value into a 16-bit value. The value is assumed to fit in 16-bit, otherwise the result is undefined */
        [MethodImpl(INLINE_ATTR)]
        public static short EXTRACT16(int x)
        {
            return unchecked((short)x);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int EXTEND32(int x)
        {
            return x;
        }

        [MethodImpl(INLINE_ATTR)]
        public static int SHR16(int a, int shift)
        {
            return ((a) >> (shift));
        }

        //        /** Arithmetic shift-left of a 16-bit value */
        [MethodImpl(INLINE_ATTR)]
        public static short SHL16(short a, int shift)
        {
            return unchecked((short)(unchecked((ushort)a) << shift));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int SHL16(int a, int shift)
        {
            return unchecked(((int)(unchecked((unchecked((uint)(a)) << (shift))))));
        }

        //        /** Arithmetic shift-right of a 32-bit value */
        [MethodImpl(INLINE_ATTR)]
        public static int SHR32(int a, int shift)
        {
            return a >> shift;
        }

        //        /** Arithmetic shift-left of a 32-bit value */
        [MethodImpl(INLINE_ATTR)]
        public static int SHL32(int a, int shift)
        {
            return unchecked(((int)(unchecked((unchecked((uint)(a)) << (shift))))));
        }

        //        /** 32-bit arithmetic shift right with rounding-to-nearest instead of rounding down */
        [MethodImpl(INLINE_ATTR)]
        public static int PSHR32(int a, int shift)
        {
            return (SHR32((a) + ((EXTEND32(1) << ((shift)) >> 1)), shift));
        }

        //        /** 32-bit arithmetic shift right where the argument can be negative */
        [MethodImpl(INLINE_ATTR)]
        public static int VSHR32(int a, int shift)
        {
            return (((shift) > 0) ? SHR32(a, shift) : SHL32(a, -(shift)));
        }

        //        /** "RAW" macros, should not be used outside of this header file */
        [MethodImpl(INLINE_ATTR)]
        private static int SHR(int a, int shift)
        {
            return ((a) >> (shift));
        }

        [MethodImpl(INLINE_ATTR)]
        private static int SHL(int a, int shift)
        {
            return SHL32(a, shift);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int ROUND16(int x, int a)
        {
            return PSHR32((x), (a));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int HALF16(int x)
        {
            return (SHR32(x, 1));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int HALF32(int x)
        {
            return (SHR32(x, 1));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int ADD16(int a, int b)
        {
            return (a + b);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int SUB16(int a, int b)
        {
            return (a - b);
        }

        //        /** Add two 32-bit values */
        [MethodImpl(INLINE_ATTR)]
        public static int ADD32(int a, int b)
        {
            return ((int)(a) + (int)(b));
        }

        //        /** Subtract two 32-bit values */
        [MethodImpl(INLINE_ATTR)]
        public static int SUB32(int a, int b)
        {
            return ((int)(a) - (int)(b));
        }

        //        /* (opus_val32)(opus_val16) gives TI compiler a hint that it's 16x16->32 multiply */
        //        /** 16x16 multiplication where the result fits in 32 bits */
        //#define MULT16_16(a,b)     (((opus_val32)(opus_val16)(a))*((opus_val32)(opus_val16)(b)))
        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16(int a, int b)
        {
            return a * b;
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16(short a, short b)
        {
            return a * b;
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MAC16_16(int c, short a, short b)
        {
            return c + (a * b);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MAC16_16(int c, int a, int b)
        {
            return c + (a * b);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MAC16_32_Q15(int c, int a, int b)
        {
            return ADD32((c), ADD32(MULT16_16((a), SHR((b), 15)), SHR(MULT16_16((a), ((b) & 0x00007fff)), 15)));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16_Q14(int a, int b)
        {
            return (SHR(MULT16_16((a), (b)), 14));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16_Q15(int a, int b)
        {
            return (SHR(MULT16_16((a), (b)), 15));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MULT16_16_P15(int a, int b)
        {
            return (SHR(ADD32(16384, MULT16_16((a), (b))), 15));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int DIV32_16(int a, int b)
        {
            return a / b;
        }

        //        /** Divide a 32-bit value by a 32-bit value. Result fits in 32 bits */
        //#define DIV32(a,b) (((opus_val32)(a))/((opus_val32)(b)))
        [MethodImpl(INLINE_ATTR)]
        public static int DIV32(int a, int b)
        {
            return a / b;
        }

        [MethodImpl(INLINE_ATTR)]
        public static short MAX(short a, short b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static short MIN16(short a, short b)
        {
            return ((a) < (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static short MAX16(short a, short b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MIN16(int a, int b)
        {
            return ((a) < (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MAX16(int a, int b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static float MAX16(float a, float b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int IMIN(int a, int b)
        {
            return ((a) < (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static uint IMIN(uint a, uint b)
        {
            return ((a) < (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int IMAX(int a, int b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MIN32(int a, int b)
        {
            return ((a) < (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int MAX32(int a, int b)
        {
            return ((a) > (b) ? (a) : (b));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int ABS16(int x)
        {
            return ((x) < 0 ? (-(x)) : (x));
        }

        [MethodImpl(INLINE_ATTR)]
        public static short ABS16(short x)
        {
            return (short)(((x) < 0 ? (-(x)) : (x)));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int ABS32(int x)
        {
            return ((x) < 0 ? (-(x)) : (x));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int celt_udiv(int n, int d)
        {
            Inlines.OpusAssert(d > 0);
            return n / d;
        }

        [MethodImpl(INLINE_ATTR)]
        public static int celt_sudiv(int n, int d)
        {
            Inlines.OpusAssert(d > 0);
            return n / d;
        }

        //#define celt_div(a,b) MULT32_32_Q31((opus_val32)(a),celt_rcp(b))
        [MethodImpl(INLINE_ATTR)]
        public static int celt_div(int a, int b)
        {
            return MULT32_32_Q31((int)(a), celt_rcp(b));
        }

        /** Integer log in base2. Undefined for zero and negative numbers */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_ilog2(int x)
        {
            Inlines.OpusAssert(x > 0, "celt_ilog2() only defined for strictly positive numbers");
#if DEBUG_MACROS
            if (x <= 0)
                throw new ArgumentException("celt_ilog2() only defined for strictly positive numbers");
#endif
            return (EC_ILOG((uint)x) - 1);
        }

        /** Integer log in base2. Defined for zero, but not for negative numbers */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_zlog2(int x)
        {
            return x <= 0 ? 0 : celt_ilog2(x);
        }

        [MethodImpl(INLINE_ATTR)]
        public static int celt_maxabs32(int[] x, int x_ptr, int len)
        {
            int i;
            int maxval = 0;
            int minval = 0;
            for (i = x_ptr; i < x_ptr + len; i++)
            {
                maxval = MAX32(maxval, x[i]);
                minval = MIN32(minval, x[i]);
            }
            return MAX32(maxval, 0 - minval);
        }

        [MethodImpl(INLINE_ATTR)]
        public static short celt_maxabs32(short[] x, int x_ptr, int len)
        {
            int i;
            short maxval = 0;
            short minval = 0;
            for (i = x_ptr; i < x_ptr + len; i++)
            {
                maxval = MAX16(maxval, x[i]);
                minval = MIN16(minval, x[i]);
            }
            return MAX(maxval, (short)(0 - minval));
        }

        /// <summary>
        /// Multiplies two 16-bit fractional values. Bit-exactness of this macro is important
        /// </summary>
        /// <param name="a"></param>
        /// <param name="b"></param>
        /// <returns></returns>
        [MethodImpl(INLINE_ATTR)]
        public static int FRAC_MUL16(int a, int b)
        {
            return ((16384 + ((int)((short)a * (short)b))) >> 15);
        }

        /// <summary>
        /// Compute floor(sqrt(_val)) with exact arithmetic.
        /// This has been tested on all possible 32-bit inputs.
        /// </summary>
        /// <param name="_val"></param>
        /// <returns></returns>
        [MethodImpl(INLINE_ATTR)]
        public static uint isqrt32(uint _val)
        {
#if PARITY
            uint b;
            uint g;
            int bshift;
            /*Uses the second method from
               http://www.azillionmonkeys.com/qed/sqroot.html
              The main idea is to search for the largest binary digit b such that
               (g+b)*(g+b) <= _val, and add it to the solution g.*/
            g = 0;
            bshift = (EC_ILOG(_val) - 1) >> 1;
            b = 1U << bshift;
            do
            {
                uint t;
                t = (((uint)g << 1) + b) << bshift;
                if (t <= _val)
                {
                    g += b;
                    _val -= t;
                }
                b >>= 1;
                bshift--;
            }
            while (bshift >= 0);
            return g;
#else
            // This is 100x faster
            return (uint)Math.Sqrt(_val);
#endif
        }

        /** Sqrt approximation (QX input, QX/2 output) */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_sqrt(int x)
        {
#if PARITY
            int k;
            short n;
            int rt;

            if (x == 0)
                return 0;
            else if (x >= 1073741824)
                return 32767;
            k = (celt_ilog2(x) >> 1) - 7;
            x = VSHR32(x, 2 * k);
            n = (short)(x - 32768);
            rt = ADD16(sqrt_C[0], MULT16_16_Q15(n, ADD16(sqrt_C[1], MULT16_16_Q15(n, ADD16(sqrt_C[2],
                       MULT16_16_Q15(n, ADD16(sqrt_C[3], MULT16_16_Q15(n, (sqrt_C[4])))))))));
            rt = VSHR32(rt, 7 - k);
            return rt;
#else
            // This is 100x faster
            return (int)Math.Sqrt(x);
#endif
        }

        /** Reciprocal approximation (Q15 input, Q16 output) */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_rcp(int x)
        {
#if PARITY
            int i;
            int n;
            int r;
            Inlines.OpusAssert(x > 0, "celt_rcp() only defined for positive values");
            i = celt_ilog2(x);
            /* n is Q15 with range [0,1). */
            n = VSHR32(x, i - 15) - 32768;
            /* Start with a linear approximation:
               r = 1.8823529411764706-0.9411764705882353*n.
               The coefficients and the result are Q14 in the range [15420,30840].*/
            r = ADD16(30840, MULT16_16_Q15(-15420, n));
            /* Perform two Newton iterations:
               r -= r*((r*n)-1.Q15)
                  = r*((r*n)+(r-1.Q15)). */
            r = SUB16(r, MULT16_16_Q15(r,
                      ADD16(MULT16_16_Q15(r, n), ADD16(r, -32768))));
            /* We subtract an extra 1 in the second iteration to avoid overflow; it also
                neatly compensates for truncation error in the rest of the process. */
            r = SUB16(r, ADD16(1, MULT16_16_Q15(r,
                      ADD16(MULT16_16_Q15(r, n), ADD16(r, -32768)))));
            /* r is now the Q15 solution to 2/(n+1), with a maximum relative error
                of 7.05346E-5, a (relative) RMSE of 2.14418E-5, and a peak absolute
                error of 1.24665/32768. */
            return VSHR32(EXTEND32(r), i - 16);
#else
            // 50x faster
            return (int)(((float)(1 << 16) * (float)(1 << 15)) / ((float)x));
#endif
        }

        /** Reciprocal sqrt approximation in the range [0.25,1) (Q16 in, Q14 out) */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_rsqrt_norm(int x)
        {
            int n;
            int r;
            int r2;
            int y;
            /* Range of n is [-16384,32767] ([-0.5,1) in Q15). */
            n = x - 32768;
            /* Get a rough initial guess for the root.
               The optimal minimax quadratic approximation (using relative error) is
                r = 1.437799046117536+n*(-0.823394375837328+n*0.4096419668459485).
               Coefficients here, and the final result r, are Q14.*/
            r = ADD16(23557, MULT16_16_Q15(n, ADD16(-13490, MULT16_16_Q15(n, 6713))));
            /* We want y = x*r*r-1 in Q15, but x is 32-bit Q16 and r is Q14.
               We can compute the result from n and r using Q15 multiplies with some
                adjustment, carefully done to avoid overflow.
               Range of y is [-1564,1594]. */
            r2 = MULT16_16_Q15(r, r);
            y = SHL16(SUB16(ADD16(MULT16_16_Q15(r2, n), r2), 16384), 1);
            /* Apply a 2nd-order Householder iteration: r += r*y*(y*0.375-0.5).
               This yields the Q14 reciprocal square root of the Q16 x, with a maximum
                relative error of 1.04956E-4, a (relative) RMSE of 2.80979E-5, and a
                peak absolute error of 2.26591/16384. */
            return ADD16(r, MULT16_16_Q15(r, MULT16_16_Q15(y,
                       SUB16(MULT16_16_Q15(y, 12288), 16384))));
        }

        [MethodImpl(INLINE_ATTR)]
        public static int frac_div32(int a, int b)
        {
            int rcp;
            int result, rem;
            int shift = celt_ilog2(b) - 29;
            a = VSHR32(a, shift);
            b = VSHR32(b, shift);
            /* 16-bit reciprocal */
            rcp = ROUND16(celt_rcp(ROUND16(b, 16)), 3);
            result = MULT16_32_Q15(rcp, a);
            rem = PSHR32(a, 2) - MULT32_32_Q31(result, b);
            result = ADD32(result, SHL32(MULT16_32_Q15(rcp, rem), 2));
            if (result >= 536870912)       /*  2^29 */
                return 2147483647;          /*  2^31 - 1 */
            else if (result <= -536870912) /* -2^29 */
                return -2147483647;         /* -2^31 */
            else
                return SHL32(result, 2);
        }

        /** Base-2 logarithm approximation (log2(x)). (Q14 input, Q10 output) */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_log2(int x)
        {
#if PARITY
            int i;
            int n, frac;
            /* -0.41509302963303146, 0.9609890551383969, -0.31836011537636605,
                0.15530808010959576, -0.08556153059057618 */
            if (x == 0)
                return -32767;
            i = celt_ilog2(x);
            n = VSHR32(x, i - 15) - 32768 - 16384;
            frac = ADD16(log2_C0, MULT16_16_Q15(n, ADD16(15746, MULT16_16_Q15(n, ADD16(-5217, MULT16_16_Q15(n, ADD16(2545, MULT16_16_Q15(n, -1401))))))));
            return SHL16((short)(i - 13), 10) + SHR16(frac, 4);
#else
            return (int)((float)(1 << 10) * (float)Math.Log10(x / (float)(1 << 14)) / (float)Math.Log10(2));
#endif
        }
        
        /* Atan approximation using a 4th order polynomial. Input is in Q15 format
           and normalized by pi/4. Output is in Q15 format */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_atan01(int x)
        {
            return MULT16_16_P15(x, ADD32(32767, MULT16_16_P15(x, ADD32(-21, MULT16_16_P15(x, ADD32(-11943, MULT16_16_P15(4936, x)))))));
        }

        /* atan2() approximation valid for positive input values */
        [MethodImpl(INLINE_ATTR)]
        public static int celt_atan2p(int y, int x)
        {
            if (y < x)
            {
                int arg;
                arg = celt_div(SHL32(EXTEND32(y), 15), x);
                if (arg >= 32767)
                    arg = 32767;
                return SHR32(celt_atan01(EXTRACT16(arg)), 1);
            }
            else {
                int arg;
                arg = celt_div(SHL32(EXTEND32(x), 15), y);
                if (arg >= 32767)
                    arg = 32767;
                return 25736 - SHR16(celt_atan01(EXTRACT16(arg)), 1);
            }
        }

        [MethodImpl(INLINE_ATTR)]
        public static int celt_cos_norm(int x)
        {
            x = x & 0x0001ffff;
            if (x > SHL32(EXTEND32(1), 16))
                x = SUB32(SHL32(EXTEND32(1), 17), x);
            if ((x & 0x00007fff) != 0)
            {
                if (x < SHL32(EXTEND32(1), 15))
                {
                    return _celt_cos_pi_2(EXTRACT16(x));
                }
                else {
                    return NEG32(_celt_cos_pi_2(EXTRACT16(65536 - x))); // opus bug: should be neg32?
                }
            }
            else {
                if ((x & 0x0000ffff) != 0)
                    return 0;
                else if ((x & 0x0001ffff) != 0)
                    return -32767;
                else
                    return 32767;
            }
        }

        [MethodImpl(INLINE_ATTR)]
        public static int _celt_cos_pi_2(int x)
        {
            int x2;

            x2 = MULT16_16_P15(x, x);
            return ADD32(1, MIN32(32766, ADD32(SUB16(32767, x2), MULT16_16_P15(x2, ADD32(-7651, MULT16_16_P15(x2, ADD32(8277, MULT16_16_P15(-626, x2))))))));
        }
#endregion
#region SILK

#if UNSAFE
        [MethodImpl(INLINE_ATTR)]
        public static unsafe long silk_inner_prod16_aligned_64(
            short* inVec1,             /*    I input vector 1                                              */
            short* inVec2,             /*    I input vector 2                                              */
            int len                 /*    I vector lengths                                              */
        )
        {
            int i;
            long sum = 0;
            for (i = 0; i < len; i++)
            {
                sum = silk_SMLALBB(sum, inVec1[i], inVec2[i]);
            }
            return sum;
        }
#endif


        #endregion

        #region EntropyCoder helper functions, common to both projects

        /// <summary>
        /// returns the value that has fewer higher-order bits, ignoring sign bit (? I think?)
        /// </summary>
        /// <param name="a"></param>
        /// <param name="b"></param>
        /// <returns></returns>
        [MethodImpl(INLINE_ATTR)]
        public static uint EC_MINI(uint a, uint b)
        {
            return unchecked(a + ((b - a) & ((b < a) ? 0xFFFFFFFFU : 0)));
        }

        //public static int clz_fast(uint x)
        //{
        //    x |= (x >> 1);
        //    x |= (x >> 2);
        //    x |= (x >> 4);
        //    x |= (x >> 8);
        //    x |= (x >> 16);
        //    uint y = x - ((x >> 1) & 0x55555555);
        //    y = (((y >> 2) & 0x33333333) + (y & 0x33333333));
        //    y = (((y >> 4) + y) & 0x0f0f0f0f);
        //    y += (y >> 8);
        //    y += (y >> 16);
        //    y = (y & 0x0000003f);
        //    return (int)(32 - y);
        //}

        /// <summary>
        /// returns inverse base-2 log of a value
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        [MethodImpl(INLINE_ATTR)]
        public static int EC_ILOG(uint x)
        {
#if PARITY
            if(x == 0)
                return 1;
            x |= (x >> 1);
            x |= (x >> 2);
            x |= (x >> 4);
            x |= (x >> 8);
            x |= (x >> 16);
            uint y = x - ((x >> 1) & 0x55555555);
            y = (((y >> 2) & 0x33333333) + (y & 0x33333333));
            y = (((y >> 4) + y) & 0x0f0f0f0f);
            y += (y >> 8);
            y += (y >> 16);
            y = (y & 0x0000003f);
            return (int)y;
#else
            // On a Pentium M, this branchless version tested as the fastest on
            // 1,000,000,000 random 32-bit integers, edging out a similar version with
            // branches, and a 256-entry LUT version.
            int ret;
            int m;
            ret = x == 0 ? 0 : 1;
            m = ((x & 0xFFFF0000U) == 0 ? 0 : 1) << 4;
            x >>= m;
            ret |= m;
            m = ((x & 0xFF00U) == 0 ? 0 : 1) << 3;
            x >>= m;
            ret |= m;
            m = ((x & 0xF0U) == 0 ? 0 : 1) << 2;
            x >>= m;
            ret |= m;
            m = ((x & 0xCU) == 0 ? 0 : 1) << 1;
            x >>= m;
            ret |= m;
            ret += (x & 0x2U) == 0 ? 0 : 1;
            return ret;
#endif
        }

#endregion

#region C++ Math

        [MethodImpl(INLINE_ATTR)]
        public static int abs(int a)
        {
            if (a < 0)
                return 0 - a;
            return a;
        }

#endregion
    }
}
