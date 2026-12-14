#include "lzma/Alloc.h"
#include "lzma/Lzma2Dec.h"
#include "lzma/Lzma2Enc.h"

#if defined(_WIN32) && defined(NANO_SHARED)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT
#endif

EXPORT int nano_compress(const Byte *source, size_t count, Byte *dest, size_t *length, int level)
{
    CLzma2EncProps settings;
    Lzma2EncProps_Init(&settings);
    settings.lzmaProps.level = level;
    settings.lzmaProps.dictSize = (UInt32)(count < 65536 ? 65536 : count);
    settings.numTotalThreads = 1;
    CLzma2EncHandle encoder = Lzma2Enc_Create(&g_Alloc, &g_Alloc);
    if (!encoder)
    {
        return SZ_ERROR_MEM;
    }
    SRes result = Lzma2Enc_SetProps(encoder, &settings);
    if (result == SZ_OK)
    {
        dest[0] = Lzma2Enc_WriteProperties(encoder);
        size_t size = *length - 1;
        result = Lzma2Enc_Encode2(encoder, NULL, dest + 1, &size, NULL, source, count, NULL);
        *length = size + 1;
    }
    Lzma2Enc_Destroy(encoder);
    return result;
}

EXPORT int nano_decompress(const Byte *source, size_t count, Byte *dest, size_t length)
{
    if (count < 2 || source[0] > 24)
    {
        return SZ_ERROR_DATA;
    }
    ELzmaStatus status;
    size_t input = count - 1;
    size_t output = length;
    SRes result = Lzma2Decode(dest, &output, source + 1, &input, source[0],
        LZMA_FINISH_END, &status, &g_Alloc);
    return result == SZ_OK && status == LZMA_STATUS_FINISHED_WITH_MARK &&
        output == length && input == count - 1 ? SZ_OK : SZ_ERROR_DATA;
}
