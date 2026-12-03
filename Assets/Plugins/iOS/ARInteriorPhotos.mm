// Saves a JPEG to the iOS Photos library (add-only access) and reports the result to Unity.
// Used by ARInterior.Capture.ARPhotoCapture. Requires NSPhotoLibraryAddUsageDescription (set by the iOS build
// post-processor) and Photos.framework (linked by the same post-processor).
#import <Foundation/Foundation.h>
#import <Photos/Photos.h>

extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);

static void ARInteriorReportPhoto(NSString* object, NSString* method, NSString* message)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage(object.UTF8String, method.UTF8String, message.UTF8String);
    });
}

extern "C" void ARInterior_SavePhotoToLibrary(const unsigned char* bytes, int length, const char* gameObject, const char* callback)
{
    if (bytes == NULL || length <= 0 || gameObject == NULL || callback == NULL)
        return;
    NSData* data = [NSData dataWithBytes:bytes length:(NSUInteger)length];
    NSString* object = [NSString stringWithUTF8String:gameObject];
    NSString* method = [NSString stringWithUTF8String:callback];

    void (^save)(void) = ^{
        [[PHPhotoLibrary sharedPhotoLibrary] performChanges:^{
            PHAssetCreationRequest* request = [PHAssetCreationRequest creationRequestForAsset];
            [request addResourceWithType:PHAssetResourceTypePhoto data:data options:nil];
        } completionHandler:^(BOOL success, NSError* error) {
            NSString* result = success ? @"ok"
                : [NSString stringWithFormat:@"error:%@", error.localizedDescription ?: @"unknown"];
            ARInteriorReportPhoto(object, method, result);
        }];
    };

    PHAuthorizationStatus status = [PHPhotoLibrary authorizationStatusForAccessLevel:PHAccessLevelAddOnly];
    if (status == PHAuthorizationStatusAuthorized || status == PHAuthorizationStatusLimited)
    {
        save();
        return;
    }

    if (status == PHAuthorizationStatusNotDetermined)
    {
        [PHPhotoLibrary requestAuthorizationForAccessLevel:PHAccessLevelAddOnly handler:^(PHAuthorizationStatus granted) {
            if (granted == PHAuthorizationStatusAuthorized || granted == PHAuthorizationStatusLimited)
                save();
            else
                ARInteriorReportPhoto(object, method, @"denied");
        }];
        return;
    }

    ARInteriorReportPhoto(object, method, @"denied");
}
