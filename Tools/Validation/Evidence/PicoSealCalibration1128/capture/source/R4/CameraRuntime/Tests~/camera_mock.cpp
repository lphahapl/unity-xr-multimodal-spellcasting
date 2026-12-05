// The test executes the production bridge with official typed PFNs; no device or OpenXR loader is started.
#include "../Native~/pico_rgb_capture.cpp"
#include <cassert>
#include <string>
#include <vector>
#include <algorithm>

namespace mock {
XrInstance instance = reinterpret_cast<XrInstance>(0x11);
XrSession session = reinterpret_cast<XrSession>(0x12);
XrCameraDevicePICO device = reinterpret_cast<XrCameraDevicePICO>(0x13);
XrCameraCaptureSessionPICO stream = reinterpret_cast<XrCameraCaptureSessionPICO>(0x14);
bool left, right, pending, noUpdate, malformed, convertFails, permissionFails, beginFails, releaseFails;
bool missingFunction;
uint8_t pixels[24];
XrTime stamp;
XrFutureEXT next;
int queries, releases, cancels, polls, dDevices, dCaptures, ends, begins, converts;
std::vector<XrTime> cursor;
void reset()
{
    rgb_stop();
    left = right = true;
    pending = noUpdate = malformed = convertFails = permissionFails = beginFails = releaseFails = missingFunction = false;
    stamp = 4321000000; next = 0; cursor.clear();
    queries = releases = cancels = polls = dDevices = dCaptures = ends = begins = converts = 0;
    std::memset(pixels, 8, sizeof(pixels));
}
XrResult XRAPI_CALL xrEnumerateAvailableCamerasPICO(XrInstance i, const XrAvailableCamerasEnumerateInfoPICO* args, uint32_t size, uint32_t* count, XrCameraIdPICO* ids)
{
    ++queries; assert(i == instance && args->type == XR_TYPE_AVAILABLE_CAMERAS_ENUMERATE_INFO_PICO);
    auto props = args->properties; auto caps = args->capabilities;
    assert(props->propertyCount == 3 && caps->capabilityCount == 2);
    assert(props->properties[0]->type == XR_TYPE_CAMERA_PROPERTY_FACING_PICO);
    assert(reinterpret_cast<XrCameraPropertyFacingPICO*>(props->properties[0])->facing == XR_CAMERA_FACING_WORLD_PICO);
    auto side = reinterpret_cast<XrCameraPropertyPositionPICO*>(props->properties[1])->position;
    assert(reinterpret_cast<XrCameraPropertyCameraTypePICO*>(props->properties[2])->cameraType == XR_CAMERA_TYPE_PASSTHROUGH_COLOR_PICO);
    assert(reinterpret_cast<XrCameraCapabilityImageFormatPICO*>(caps->capabilities[0])->format == XR_CAMERA_IMAGE_FORMAT_RGBA_8888_PICO);
    assert(reinterpret_cast<XrCameraCapabilityDataTransferTypePICO*>(caps->capabilities[1])->transferType == XR_CAMERA_DATA_TRANSFER_TYPE_RAW_BUFFER_PICO);
    *count = (side == XR_CAMERA_POSITION_LEFT_PICO ? left : right) ? 1 : 0;
    if (size && *count) ids[0] = side == XR_CAMERA_POSITION_LEFT_PICO ? 51 : 52;
    return XR_SUCCESS;
}
XrResult XRAPI_CALL xrCreateCameraDeviceAsyncPICO(XrInstance i,const XrCameraDeviceCreateInfoPICO* info,XrFutureEXT* f)
{ assert(i == instance && info->cameraId == (left ? 51 : 52)); *f = next = reinterpret_cast<XrFutureEXT>(1); return XR_SUCCESS; }
XrResult XRAPI_CALL xrPollFutureEXT(XrInstance i,const XrFuturePollInfoEXT* info,XrFuturePollResultEXT* result)
{ assert(i == instance && info->future == next); ++polls; result->state = pending ? XR_FUTURE_STATE_PENDING_EXT : XR_FUTURE_STATE_READY_EXT; return XR_SUCCESS; }
XrResult XRAPI_CALL xrCancelFutureEXT(XrInstance i,const XrFutureCancelInfoEXT* info)
{ assert(i == instance && info->future == next); ++cancels; return XR_SUCCESS; }
XrResult XRAPI_CALL xrCreateCameraDeviceCompletePICO(XrInstance i,XrFutureEXT f,XrCreateCameraDeviceCompletionPICO* done)
{ assert(i == instance && f == next); done->futureResult = XR_SUCCESS; done->device = device; return XR_SUCCESS; }
XrResult XRAPI_CALL xrDestroyCameraDevicePICO(XrCameraDevicePICO d) { assert(d==device); ++dDevices; return XR_SUCCESS; }
XrResult XRAPI_CALL xrCreateCameraCaptureSessionAsyncPICO(XrSession s,const XrCameraCaptureSessionCreateInfoPICO* info,XrFutureEXT* f)
{ assert(s == session && info->camera == device && info->configCount == 2); *f = next = reinterpret_cast<XrFutureEXT>(2); return XR_SUCCESS; }
XrResult XRAPI_CALL xrCreateCameraCaptureSessionCompletePICO(XrSession s,XrFutureEXT f,XrCreateCameraCaptureSessionCompletionPICO* done)
{ assert(s == session && f == next); done->futureResult = XR_SUCCESS; done->captureSession = stream; return XR_SUCCESS; }
XrResult XRAPI_CALL xrDestroyCameraCaptureSessionPICO(XrCameraCaptureSessionPICO s)
{ assert(s == stream); ++dCaptures; return XR_SUCCESS; }
XrResult XRAPI_CALL xrBeginCameraCapturePICO(XrCameraCaptureSessionPICO s,XrCameraCaptureBeginInfoPICO*)
{ assert(s == stream); ++begins; return beginFails ? XR_ERROR_CAMERA_OCCUPIED_PICO : XR_SUCCESS; }
XrResult XRAPI_CALL xrEndCameraCapturePICO(XrCameraCaptureSessionPICO s)
{ assert(s == stream); ++ends; return XR_SUCCESS; }
XrResult XRAPI_CALL xrAcquireCameraImagePICO(XrCameraCaptureSessionPICO s,const XrCameraImageAcquireInfoPICO* info,XrCameraImagePICO* out)
{ assert(s==stream); cursor.push_back(info->lastCaptureTime); if (noUpdate) return XR_CAMERA_IMAGE_NO_UPDATE_PICO;
    out->captureTime=stamp; out->imageId=42; return XR_SUCCESS; }
XrResult XRAPI_CALL xrGetCameraImageDataPICO(XrCameraCaptureSessionPICO s,XrCameraImageIdPICO id,XrCameraImageDataBaseHeaderPICO* data)
{ assert(s == stream && id == 42 && data->type == XR_TYPE_CAMERA_IMAGE_DATA_RAW_BUFFER_PICO);
    if (permissionFails) return XR_ERROR_PERMISSION_INSUFFICIENT;
    auto out = reinterpret_cast<XrCameraImageDataRawBufferPICO*>(data);
    out->buffer=pixels; out->width=2; out->height=2; out->stride=12; out->pixelStride=4; out->bytesPerPixel=4;
    out->bufferSize=malformed ? 19 : 24; return XR_SUCCESS; }
XrResult XRAPI_CALL xrReleaseCameraImagePICO(XrCameraCaptureSessionPICO s,XrCameraImageIdPICO id)
{ assert(s==stream && id==42); ++releases; std::memset(pixels, 0xff, sizeof(pixels)); return releaseFails ? XR_ERROR_RUNTIME_FAILURE : XR_SUCCESS; }
XrResult XRAPI_CALL convert(XrInstance i,XrTime raw,struct timespec* ts)
{ assert(i==instance && raw==stamp); ++converts; ts->tv_sec=3; ts->tv_nsec=500;
    return convertFails ? XR_ERROR_TIME_INVALID : XR_SUCCESS; }
XrResult XRAPI_CALL getProc(XrInstance i,const char* name,PFN_xrVoidFunction* out)
{
    assert(i == instance);
    if (missingFunction && std::string(name)=="xrCancelFutureEXT") return XR_ERROR_FUNCTION_UNSUPPORTED;
#define GIVE(fn) if (std::strcmp(name, #fn)==0) { PFN_##fn typed=&fn; *out=reinterpret_cast<PFN_xrVoidFunction>(typed); return XR_SUCCESS; }
    CAMERA_FUNCTIONS(GIVE)
#undef GIVE
    if (std::strcmp(name,"xrConvertTimeToTimespecTimeKHR")==0)
    { PFN_xrConvertTimeToTimespecTimeKHR typed=&convert; *out=reinterpret_cast<PFN_xrVoidFunction>(typed); return XR_SUCCESS; }
    return XR_ERROR_FUNCTION_UNSUPPORTED;
}
int start(bool withClock=true) { return rgb_start(&getProc,uintptr_t(instance),uintptr_t(session),withClock?1:0); }
void open(bool clock=true)
{
    CpuFrame frame; assert(start(clock)==0); assert(rgb_poll(&frame)==0); assert(rgb_poll(&frame)==0); assert(begins==1);
}
bool is(const char* prefix) { return std::string(rgb_status()).find(prefix)==0; }
}

int main()
{
    using namespace mock;
    CpuFrame frame{};
    reset(); assert(start()==0); pending=true; assert(rgb_poll(&frame)==0 && polls==1 && !begins);
    rgb_stop(); rgb_stop(); assert(cancels==1 && !dDevices); std::puts("PASS poll once; cancel pending device; idempotent stop");
    reset(); assert(start()==0); assert(rgb_poll(&frame)==0); rgb_stop();
    assert(cancels==1 && dDevices==1 && !dCaptures); std::puts("PASS cancel pending session before camera destruction");
    reset(); left=false; open(); assert(queries==3 && rgb_poll(&frame)==1 && frame.side==2 && frame.cameraId==52);
    assert(frame.captureTime==stamp && frame.convertedTimeValid && frame.captureMonotonicNs==3000000500LL);
    assert(frame.rowStride==12 && frame.pixelStride==4 && frame.length==24 && frame.bytes[0]==8);
    std::vector<uint8_t> owned(frame.bytes,frame.bytes+frame.length);
    assert(rgb_release()==0 && owned[0]==8 && pixels[0]==255); ++stamp;
    assert(rgb_poll(&frame)==1 && frame.imageId==42 && cursor.back()==stamp-1); assert(rgb_release()==0);
    assert(rgb_poll(&frame)==0 && is("waiting: nonadvancing") && releases==3);
    noUpdate=true; assert(rgb_poll(&frame)==0 && !frame.bytes && releases==3);
    rgb_stop(); assert(dDevices==1 && dCaptures==1 && ends==1);
    std::puts("PASS right fallback; padded layout; owned copy; mapped clock; reused ID; stale and no-update; release/teardown");
    reset(); open(false); assert(rgb_poll(&frame)==1 && frame.side==1 && !frame.convertedTimeValid && !converts);
    assert(rgb_release()==0); std::puts("PASS left discovery; optional extension absent leaves raw clock");
    reset(); open(); convertFails=true; assert(rgb_poll(&frame)==1 && !frame.convertedTimeValid && frame.captureTime==stamp);
    rgb_stop(); assert(releases==1); std::puts("PASS optional clock call failure; close with held frame");
    reset(); left=right=false; assert(start()<0 && is("unavailable: no matching")); assert(!begins);
    reset(); missingFunction=true; assert(start()<0 && is("unavailable: xrCancelFutureEXT"));
    std::puts("PASS unavailable camera or required dispatch, no camera session");
    reset(); assert(start()==0); cap.requestedAt-=std::chrono::seconds(16); assert(rgb_poll(&frame)<0 && cancels==1);
    std::puts("PASS future timeout cancels and reports");
    reset(); open(); malformed=true; assert(rgb_poll(&frame)<0 && !frame.bytes && releases==1 && ends==1 && dCaptures==1);
    std::puts("PASS truncated runtime buffer rejected and released");
    reset(); open(); permissionFails=true; assert(rgb_poll(&frame)<0 && is("unavailable: xrGetCameraImageDataPICO") && releases==1 && ends==1);
    std::puts("PASS revoked camera permission after acquire; held image and both handles cleaned");
    reset(); beginFails=true; assert(start()==0 && rgb_poll(&frame)==0 && rgb_poll(&frame)<0);
    assert(is("unavailable: xrBeginCameraCapturePICO") && !ends && dDevices==1 && dCaptures==1);
    std::puts("PASS camera occupied at begin, partial creation cleanup");
    reset(); open(); assert(rgb_poll(&frame)==1); releaseFails=true; assert(rgb_release()<0 && releases==1 && ends==1 && dCaptures==1);
    std::puts("PASS failed release invalidates frame, destroys owning session");
    return 0;
}

