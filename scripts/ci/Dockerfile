FROM mcr.microsoft.com/dotnet/sdk:10.0-noble

RUN apt-get update && apt-get install -y --no-install-recommends \
    appstream at-spi2-core curl dbus-x11 desktop-file-utils file fonts-dejavu-core gir1.2-atspi-2.0 \
    gnupg libegl1 libfontconfig1 libgl1 libgl1-mesa-dri libglib2.0-bin libice6 libsm6 \
    libxcursor1 libxi6 libxinerama1 libxkbcommon-x11-0 libxrandr2 \
    openssl poppler-utils python3-gi shared-mime-info socat xauth xclip xdotool xvfb \
    && rm -rf /var/lib/apt/lists/* \
    && curl -fsSL https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage \
        -o /usr/local/bin/appimagetool \
    && printf '%s  %s\n' ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0 /usr/local/bin/appimagetool | sha256sum --check \
    && chmod 0755 /usr/local/bin/appimagetool

WORKDIR /work
RUN mkdir -p /home/app/.nuget/packages && chown -R app:app /work /home/app/.nuget
COPY verify.sh /ci/verify.sh
USER app
ENV HOME=/home/app DOTNET_CLI_TELEMETRY_OPTOUT=1
