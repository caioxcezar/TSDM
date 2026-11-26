FROM mcr.microsoft.com/dotnet/sdk:10.0-noble

RUN apt-get update && apt-get install -y --no-install-recommends \
    at-spi2-core curl dbus-x11 desktop-file-utils file fonts-dejavu-core gir1.2-atspi-2.0 \
    libegl1 libfontconfig1 libgl1 libgl1-mesa-dri libglib2.0-bin libice6 libsm6 \
    libxcursor1 libxi6 libxinerama1 libxkbcommon-x11-0 libxrandr2 \
    openssl python3-gi socat xauth xclip xdotool xvfb \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /work
RUN chown app:app /work
COPY verify.sh /ci/verify.sh
USER app
ENV HOME=/home/app DOTNET_CLI_TELEMETRY_OPTOUT=1
