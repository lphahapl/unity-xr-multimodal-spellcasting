// All OpenXR function types and constants come from PICO's published OpenXR loader headers.
// Unity owns both XR handles. The managed bridge serializes calls and copies a frame before release.
#include <cstdint>
#include <cstddef>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <ctime>
#include <chrono>
#include <limits>
#define XR_USE_TIMESPEC
#include "openxr/openxr_platform.h"

#ifdef _WIN32
#define RGB_API extern "C" __declspec(dllexport)
#else
#define RGB_API extern "C" __attribute__((visibility("default")))
#endif

struct CpuFrame
{
    const uint8_t* bytes;
    uint32_t length, width, height, rowStride, pixelStride, side;
    uint64_t cameraId, imageId;
    int64_t captureTime, captureMonotonicNs;
    uint32_t convertedTimeValid;
};
static_assert(sizeof(void*) == 8 && sizeof(CpuFrame) == 72, "Requires 64-bit managed/native layout");
static_assert(offsetof(CpuFrame, cameraId) == 32 && offsetof(CpuFrame, convertedTimeValid) == 64, "CPU frame ABI");
static_assert(sizeof(XrCameraImageDataRawBufferPICO) == 48 && offsetof(XrCameraImageDataRawBufferPICO, buffer) == 40, "PICO raw buffer ABI");

#define CAMERA_FUNCTIONS(X) \
    X(xrEnumerateAvailableCamerasPICO) X(xrPollFutureEXT) X(xrCancelFutureEXT) \
    X(xrCreateCameraDeviceAsyncPICO) X(xrCreateCameraDeviceCompletePICO) X(xrDestroyCameraDevicePICO) \
    X(xrCreateCameraCaptureSessionAsyncPICO) X(xrCreateCameraCaptureSessionCompletePICO) X(xrDestroyCameraCaptureSessionPICO) \
    X(xrBeginCameraCapturePICO) X(xrEndCameraCapturePICO) X(xrAcquireCameraImagePICO) X(xrGetCameraImageDataPICO) X(xrReleaseCameraImagePICO)
struct Dispatch
{
#define DECLARE(name) PFN_##name name;
    CAMERA_FUNCTIONS(DECLARE)
#undef DECLARE
    PFN_xrConvertTimeToTimespecTimeKHR convert;
};

enum class Stage { Idle, OpeningDevice, OpeningSession, Streaming, Failed };
struct Capture
{
    Stage stage;
    Dispatch api;
    XrInstance instance;
    XrSession xrSession;
    XrCameraIdPICO id;
    XrCameraPositionPICO position;
    XrFutureEXT future;
    XrCameraDevicePICO device;
    XrCameraCaptureSessionPICO session;
    XrCameraImageIdPICO heldId;
    bool capturing, held;
    XrTime last;
    std::chrono::steady_clock::time_point requestedAt;
};
static Capture cap{};
static char statusText[320] = "waiting: call TryStart";

static const char* xrName(XrResult r)
{
    switch (r)
    {
#define RESULT(name) case name: return #name;
        RESULT(XR_SUCCESS) RESULT(XR_ERROR_PERMISSION_INSUFFICIENT) RESULT(XR_ERROR_FEATURE_UNSUPPORTED)
        RESULT(XR_ERROR_FUNCTION_UNSUPPORTED) RESULT(XR_ERROR_CAMERA_OCCUPIED_PICO)
        RESULT(XR_ERROR_CAMERA_UNAVAILABLE_PICO) RESULT(XR_ERROR_SESSION_LOST)
        RESULT(XR_SESSION_LOSS_PENDING) RESULT(XR_ERROR_INSTANCE_LOST) RESULT(XR_ERROR_FUTURE_INVALID_EXT)
        RESULT(XR_ERROR_CAMERA_IMAGE_ID_INVALID_PICO) RESULT(XR_ERROR_VALIDATION_FAILURE)
#undef RESULT
        default: return "XrResult";
    }
}

static void cleanup()
{
    XrResult first = XR_SUCCESS;
    auto note = [&](XrResult r) { if (first == XR_SUCCESS && r != XR_SUCCESS) first = r; };
    if (cap.held) note(cap.api.xrReleaseCameraImagePICO(cap.session, cap.heldId));
    if (cap.future != XR_NULL_FUTURE_EXT)
    {
        XrFutureCancelInfoEXT cancel{XR_TYPE_FUTURE_CANCEL_INFO_EXT, nullptr, cap.future};
        note(cap.api.xrCancelFutureEXT(cap.instance, &cancel));
    }
    if (cap.capturing) note(cap.api.xrEndCameraCapturePICO(cap.session));
    if (cap.session) note(cap.api.xrDestroyCameraCaptureSessionPICO(cap.session));
    if (cap.device) note(cap.api.xrDestroyCameraDevicePICO(cap.device));
    cap = {};
    if (first != XR_SUCCESS)
    {
        size_t used = std::strlen(statusText);
        std::snprintf(statusText + used, sizeof(statusText) - used, "; cleanup=%d", int(first));
    }
}

static int fail(const char* what, XrResult result = XR_ERROR_RUNTIME_FAILURE)
{
    bool unavailable = result == XR_ERROR_PERMISSION_INSUFFICIENT || result == XR_ERROR_CAMERA_UNAVAILABLE_PICO ||
        result == XR_ERROR_CAMERA_OCCUPIED_PICO || result == XR_ERROR_FEATURE_UNSUPPORTED || result == XR_ERROR_FUNCTION_UNSUPPORTED;
    std::snprintf(statusText, sizeof(statusText), "%s: %s (%s %d)", unavailable ? "unavailable" : "failed", what, xrName(result), int(result));
    cleanup();
    cap.stage = Stage::Failed;
    return -1;
}

RGB_API const char* rgb_status() { return statusText; }
RGB_API void rgb_stop()
{
    std::snprintf(statusText, sizeof(statusText), "waiting: stopped");
    cleanup();
}

static XrCameraCapabilityImageFormatPICO rgba{XR_TYPE_CAMERA_CAPABILITY_IMAGE_FORMAT_PICO, nullptr, XR_CAMERA_IMAGE_FORMAT_RGBA_8888_PICO};
static XrCameraCapabilityDataTransferTypePICO raw{XR_TYPE_CAMERA_CAPABILITY_DATA_TRANSFER_TYPE_PICO, nullptr, XR_CAMERA_DATA_TRANSFER_TYPE_RAW_BUFFER_PICO};
static XrCameraCapabilityBaseHeaderPICO* config[] = {
    reinterpret_cast<XrCameraCapabilityBaseHeaderPICO*>(&rgba),
    reinterpret_cast<XrCameraCapabilityBaseHeaderPICO*>(&raw)
};

// PICO specifies that every returned ID must match ALL supplied property and capability filters.
static XrResult selectCamera(XrCameraPositionPICO side, bool& found)
{
    found = false;
    XrCameraPropertyFacingPICO front{XR_TYPE_CAMERA_PROPERTY_FACING_PICO, nullptr, XR_CAMERA_FACING_WORLD_PICO};
    XrCameraPropertyPositionPICO position{XR_TYPE_CAMERA_PROPERTY_POSITION_PICO, nullptr, side};
    XrCameraPropertyCameraTypePICO color{XR_TYPE_CAMERA_PROPERTY_CAMERA_TYPE_PICO, nullptr, XR_CAMERA_TYPE_PASSTHROUGH_COLOR_PICO};
    XrCameraPropertyBaseHeaderPICO* props[] = {
        reinterpret_cast<XrCameraPropertyBaseHeaderPICO*>(&front),
        reinterpret_cast<XrCameraPropertyBaseHeaderPICO*>(&position),
        reinterpret_cast<XrCameraPropertyBaseHeaderPICO*>(&color)};
    XrCameraPropertiesPICO properties{XR_TYPE_CAMERA_PROPERTIES_PICO, nullptr, 3, props};
    XrCameraCapabilitiesPICO capabilities{XR_TYPE_CAMERA_CAPABILITIES_PICO, nullptr, 2, config};
    XrAvailableCamerasEnumerateInfoPICO query{XR_TYPE_AVAILABLE_CAMERAS_ENUMERATE_INFO_PICO, nullptr, &properties, &capabilities};
    uint32_t count = 0;
    XrResult r = cap.api.xrEnumerateAvailableCamerasPICO(cap.instance, &query, 0, &count, nullptr);
    if (r != XR_SUCCESS || !count) return r;
    auto ids = static_cast<XrCameraIdPICO*>(std::calloc(count, sizeof(XrCameraIdPICO)));
    if (!ids) return XR_ERROR_OUT_OF_MEMORY;
    uint32_t written = 0;
    r = cap.api.xrEnumerateAvailableCamerasPICO(cap.instance, &query, count, &written, ids);
    if (r == XR_SUCCESS && written && written <= count)
    {
        cap.id = ids[0];
        cap.position = side;
        found = true;
    }
    std::free(ids);
    return r;
}

RGB_API int rgb_start(PFN_xrGetInstanceProcAddr gipa, uint64_t instance, uint64_t session, int useClock)
{
    if (cap.stage == Stage::Failed) return -1;
    if (cap.stage != Stage::Idle) return 0;
    if (!gipa || !instance || !session) return fail("Unity OpenXR instance/session/dispatch missing", XR_ERROR_HANDLE_INVALID);
    cap.instance = reinterpret_cast<XrInstance>(uintptr_t(instance));
    cap.xrSession = reinterpret_cast<XrSession>(uintptr_t(session));
#define LOAD(name) { PFN_xrVoidFunction proc = nullptr; XrResult r = gipa(cap.instance, #name, &proc); \
    if (r != XR_SUCCESS || !proc) return fail(#name, r != XR_SUCCESS ? r : XR_ERROR_FUNCTION_UNSUPPORTED); \
    cap.api.name = reinterpret_cast<PFN_##name>(proc); }
    CAMERA_FUNCTIONS(LOAD)
#undef LOAD
    if (useClock)
    {
        PFN_xrVoidFunction ptr = nullptr;
        if (gipa(cap.instance, "xrConvertTimeToTimespecTimeKHR", &ptr) == XR_SUCCESS)
            cap.api.convert = reinterpret_cast<PFN_xrConvertTimeToTimespecTimeKHR>(ptr);
    }
    bool found = false;
    for (auto side : {XR_CAMERA_POSITION_LEFT_PICO, XR_CAMERA_POSITION_RIGHT_PICO})
    {
        XrResult r = selectCamera(side, found);
        if (r != XR_SUCCESS) return fail("enumerate world RGB RAW RGBA cameras", r);
        if (found) break;
    }
    if (!found) return fail("no matching left/right world color camera with RAW_BUFFER and RGBA_8888", XR_ERROR_CAMERA_UNAVAILABLE_PICO);
    XrCameraDeviceCreateInfoPICO info{XR_TYPE_CAMERA_DEVICE_CREATE_INFO_PICO, nullptr, cap.id};
    XrResult r = cap.api.xrCreateCameraDeviceAsyncPICO(cap.instance, &info, &cap.future);
    if (r != XR_SUCCESS || !cap.future) return fail("xrCreateCameraDeviceAsyncPICO", r != XR_SUCCESS ? r : XR_ERROR_RUNTIME_FAILURE);
    cap.stage = Stage::OpeningDevice;
    cap.requestedAt = std::chrono::steady_clock::now();
    std::snprintf(statusText, sizeof(statusText), "waiting: camera device future");
    return 0;
}

static int advanceFuture()
{
    if (std::chrono::steady_clock::now() - cap.requestedAt > std::chrono::seconds(15))
        return fail("camera open future timed out");
    XrFuturePollInfoEXT info{XR_TYPE_FUTURE_POLL_INFO_EXT, nullptr, cap.future};
    XrFuturePollResultEXT result{XR_TYPE_FUTURE_POLL_RESULT_EXT};
    XrResult r = cap.api.xrPollFutureEXT(cap.instance, &info, &result);
    if (r != XR_SUCCESS) return fail("xrPollFutureEXT", r);
    if (result.state == XR_FUTURE_STATE_PENDING_EXT) return 0;
    if (result.state != XR_FUTURE_STATE_READY_EXT) return fail("unrecognized future state");
    if (cap.stage == Stage::OpeningDevice)
    {
        XrCreateCameraDeviceCompletionPICO done{XR_TYPE_CREATE_CAMERA_DEVICE_COMPLETION_PICO};
        r = cap.api.xrCreateCameraDeviceCompletePICO(cap.instance, cap.future, &done);
        if (XR_FAILED(r)) return fail("xrCreateCameraDeviceCompletePICO", r);
        cap.future = XR_NULL_FUTURE_EXT;
        if (XR_SUCCEEDED(done.futureResult)) cap.device = done.device;
        if (r != XR_SUCCESS || done.futureResult != XR_SUCCESS || !cap.device)
            return fail("camera device completion", r != XR_SUCCESS ? r : (done.futureResult != XR_SUCCESS ? done.futureResult : XR_ERROR_HANDLE_INVALID));

        XrCameraCaptureSessionCreateInfoPICO create{XR_TYPE_CAMERA_CAPTURE_SESSION_CREATE_INFO_PICO, nullptr, cap.device, 2, config};
        r = cap.api.xrCreateCameraCaptureSessionAsyncPICO(cap.xrSession, &create, &cap.future);
        if (r != XR_SUCCESS || !cap.future) return fail("xrCreateCameraCaptureSessionAsyncPICO", r != XR_SUCCESS ? r : XR_ERROR_RUNTIME_FAILURE);
        cap.stage = Stage::OpeningSession;
        cap.requestedAt = std::chrono::steady_clock::now();
        std::snprintf(statusText, sizeof(statusText), "waiting: camera capture session future");
        return 0;
    }
    XrCreateCameraCaptureSessionCompletionPICO done{XR_TYPE_CREATE_CAMERA_CAPTURE_SESSION_COMPLETION_PICO};
    r = cap.api.xrCreateCameraCaptureSessionCompletePICO(cap.xrSession, cap.future, &done);
    if (XR_FAILED(r)) return fail("xrCreateCameraCaptureSessionCompletePICO", r);
    cap.future = XR_NULL_FUTURE_EXT;
    if (XR_SUCCEEDED(done.futureResult)) cap.session = done.captureSession;
    if (r != XR_SUCCESS || done.futureResult != XR_SUCCESS || !cap.session)
        return fail("capture session completion", r != XR_SUCCESS ? r : (done.futureResult != XR_SUCCESS ? done.futureResult : XR_ERROR_HANDLE_INVALID));
    XrCameraCaptureBeginInfoPICO begin{XR_TYPE_CAMERA_CAPTURE_BEGIN_INFO_PICO};
    r = cap.api.xrBeginCameraCapturePICO(cap.session, &begin);
    if (r != XR_SUCCESS) return fail("xrBeginCameraCapturePICO", r);
    cap.capturing = true;
    cap.stage = Stage::Streaming;
    std::snprintf(statusText, sizeof(statusText), "waiting: capture began, first frame");
    return 0;
}

RGB_API int rgb_release()
{
    if (!cap.held) return 0;
    const auto id = cap.heldId;
    cap.held = false;
    XrResult r = cap.api.xrReleaseCameraImagePICO(cap.session, id);
    if (r != XR_SUCCESS) return fail("xrReleaseCameraImagePICO", r);
    return 0;
}

RGB_API int rgb_poll(CpuFrame* frame)
{
    if (!frame) return fail("missing CPU frame descriptor");
    *frame = {};
    if (cap.stage == Stage::Failed) return -1;
    if (cap.stage == Stage::Idle) return 0;
    if (cap.stage != Stage::Streaming) return advanceFuture();
    if (cap.held) return fail("previous image not yet released");
    XrCameraImageAcquireInfoPICO acquire{XR_TYPE_CAMERA_IMAGE_ACQUIRE_INFO_PICO, nullptr, cap.last};
    XrCameraImagePICO image{XR_TYPE_CAMERA_IMAGE_PICO};
    XrResult r = cap.api.xrAcquireCameraImagePICO(cap.session, &acquire, &image);
    if (r == XR_CAMERA_IMAGE_NO_UPDATE_PICO)
    {
        std::snprintf(statusText, sizeof(statusText), "waiting: no newer camera image");
        return 0;
    }
    if (r != XR_SUCCESS) return fail("xrAcquireCameraImagePICO", r);
    cap.held = true;
    cap.heldId = image.imageId;
    if (image.captureTime <= cap.last)
    {
        if (rgb_release() < 0) return -1;
        std::snprintf(statusText, sizeof(statusText), "waiting: nonadvancing camera captureTime");
        return 0;
    }
    XrCameraImageDataRawBufferPICO rawImage{XR_TYPE_CAMERA_IMAGE_DATA_RAW_BUFFER_PICO};
    r = cap.api.xrGetCameraImageDataPICO(cap.session, image.imageId, reinterpret_cast<XrCameraImageDataBaseHeaderPICO*>(&rawImage));
    if (r != XR_SUCCESS) return fail("xrGetCameraImageDataPICO", r);
    // Use runtime row stride and preserve padding. The writer expects contiguous RGBA pixels per row.
    const uint64_t rowBytes = uint64_t(rawImage.width) * 4;
    const uint64_t minSize = rawImage.height ? uint64_t(rawImage.stride) * (rawImage.height - 1) + rowBytes : 0;
    if (!rawImage.buffer || !rawImage.width || !rawImage.height || rawImage.pixelStride != 4 || rawImage.bytesPerPixel != 4 ||
        rawImage.stride < rowBytes || rawImage.stride > INT32_MAX || rawImage.height > INT32_MAX ||
        rawImage.bufferSize < minSize || rawImage.bufferSize > INT32_MAX)
        return fail("invalid/nonpacked RGBA8888 layout or truncated camera buffer");
    frame->bytes = rawImage.buffer;
    frame->length = rawImage.bufferSize;
    frame->width = rawImage.width;
    frame->height = rawImage.height;
    frame->rowStride = rawImage.stride;
    frame->pixelStride = rawImage.pixelStride;
    frame->side = cap.position == XR_CAMERA_POSITION_LEFT_PICO ? 1u : 2u;
    frame->cameraId = cap.id;
    frame->imageId = image.imageId;
    frame->captureTime = cap.last = image.captureTime;
    if (cap.api.convert)
    {
        struct timespec time{};
        if (cap.api.convert(cap.instance, image.captureTime, &time) == XR_SUCCESS && time.tv_nsec >= 0 &&
            time.tv_nsec < 1000000000 && time.tv_sec >= 0 && time.tv_sec <= (INT64_MAX - time.tv_nsec) / 1000000000LL)
        {
            frame->captureMonotonicNs = int64_t(time.tv_sec) * 1000000000LL + time.tv_nsec;
            frame->convertedTimeValid = 1;
        }
    }
    std::snprintf(statusText, sizeof(statusText), "running: %s RGBA8888", frame->side == 1 ? "left" : "right");
    return 1;
}

