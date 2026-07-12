#ifndef ZPAQ_7ZIP_CODER_H
#define ZPAQ_7ZIP_CODER_H

#include "Common/MyCom.h"
#include "7zip/ICoder.h"

namespace NZpaq7z {

Z7_CLASS_IMP_COM_1(
    CZpaqEncoder,
    ICompressCoder)
  UInt32 _level;

public:
  explicit CZpaqEncoder(UInt32 level) : _level(level) {}
};

Z7_CLASS_IMP_COM_2(
    CZpaqDecoder,
    ICompressCoder,
    ICompressSetFinishMode)
  UInt32 _level;
  bool _finishMode;

public:
  explicit CZpaqDecoder(UInt32 level)
      : _level(level), _finishMode(false) {}
};

}  // namespace NZpaq7z

#endif
