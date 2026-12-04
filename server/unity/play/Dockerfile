# Android editor image plus the Android 16 (API 36) SDK platform: Google Play has required target API 36 for new
# apps and updates since 2026-08-31, and the GameCI image for 6000.0.32f1 ships platforms up to android-35.
# ProjectSettings keep "target SDK: highest installed", so builds from this image target 36.
ARG EDITOR_IMAGE
FROM ${EDITOR_IMAGE}
ENV ANDROID_PLAYER=/opt/unity/Editor/Data/PlaybackEngines/AndroidPlayer
RUN JAVA_HOME="${ANDROID_PLAYER}/OpenJDK" "${ANDROID_PLAYER}/SDK/cmdline-tools/6.0/bin/sdkmanager" \
      --sdk_root="${ANDROID_PLAYER}/SDK" "platforms;android-36" "build-tools;36.0.0" \
    && ls "${ANDROID_PLAYER}/SDK/platforms"
