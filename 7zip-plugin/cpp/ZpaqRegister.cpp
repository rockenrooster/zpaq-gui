#include "ZpaqCoder.h"

#include "7zip/Common/RegisterCodec.h"

namespace NZpaq7z {
namespace {

// Private method IDs following 7-Zip's random-ID layout:
// 3F + developer ID 6A B3 E4 46 D1 + two-byte method number.
// Freeze these values once archives are distributed.
constexpr CMethodId kMethodIdZpaq1 = 0x3F6AB3E446D10001ULL;
constexpr CMethodId kMethodIdZpaq2 = 0x3F6AB3E446D10002ULL;
constexpr CMethodId kMethodIdZpaq3 = 0x3F6AB3E446D10003ULL;
constexpr CMethodId kMethodIdZpaq4 = 0x3F6AB3E446D10004ULL;
constexpr CMethodId kMethodIdZpaq5 = 0x3F6AB3E446D10005ULL;

template <UInt32 Level>
void *CreateDecoder() {
  return static_cast<ICompressCoder *>(new CZpaqDecoder(Level));
}

template <UInt32 Level>
void *CreateEncoder() {
  return static_cast<ICompressCoder *>(new CZpaqEncoder(Level));
}

}  // namespace

REGISTER_CODECS_VAR {
    {CreateDecoder<1>, CreateEncoder<1>, kMethodIdZpaq1, "Zpaq1", 1, false},
    {CreateDecoder<2>, CreateEncoder<2>, kMethodIdZpaq2, "Zpaq2", 1, false},
    {CreateDecoder<3>, CreateEncoder<3>, kMethodIdZpaq3, "Zpaq3", 1, false},
    {CreateDecoder<4>, CreateEncoder<4>, kMethodIdZpaq4, "Zpaq4", 1, false},
    {CreateDecoder<5>, CreateEncoder<5>, kMethodIdZpaq5, "Zpaq5", 1, false},
};

REGISTER_CODECS(Zpaq)

}  // namespace NZpaq7z
