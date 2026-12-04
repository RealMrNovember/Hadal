# Android editor image that is sure to carry the Android 16 (API 36) SDK platform: Google Play has required target
# API 36 for new apps and updates since 2026-08-31. The GameCI image for 6000.0.32f1 shipped platforms up to
# android-35; the one for 6000.0.85f2 already has android-36 (and an android-37.0 preview). HadalBuild.Build sets
# targetSdkVersion = 36 explicitly, so the preview is never picked up as "highest installed".
ARG EDITOR_IMAGE
FROM ${EDITOR_IMAGE}
ENV ANDROID_PLAYER=/opt/unity/Editor/Data/PlaybackEngines/AndroidPlayer
RUN if [ ! -d "${ANDROID_PLAYER}/SDK/platforms/android-36" ]; then \
      SDKMANAGER="$(ls -d "${ANDROID_PLAYER}"/SDK/cmdline-tools/*/bin/sdkmanager | sort -V | tail -1)" \
      && JAVA_HOME="${ANDROID_PLAYER}/OpenJDK" "${SDKMANAGER}" --sdk_root="${ANDROID_PLAYER}/SDK" "platforms;android-36" "build-tools;36.0.0"; \
    fi \
    && ls "${ANDROID_PLAYER}/SDK/platforms" "${ANDROID_PLAYER}/SDK/build-tools"
