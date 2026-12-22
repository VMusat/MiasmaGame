# ffmpeg

- **Version:** 9.0.2 full build (gyan.dev, installed with winget). Checked 2026-12-22.
- **For:** turning Godot's Movie Maker AVI (MJPEG + PCM) into a small MP4 to send to Valentin, and into contact sheets.
- **Use:** `scripts/film.ps1 -Scene <debug scene> -Seconds N -Name x` leaves `captures/x.mp4` and `captures/x.jpg` (git-ignored).
  12 s at 1280×720 take about 20 s to film and weigh 1–3 MB (`-crf 24 -preset fast -pix_fmt yuv420p`, needed by phones).
- **Contact sheet:** `select='not(mod(n\,N))',scale=480:-1,tile=4x3` with `-fps_mode passthrough` (`-vsync` was removed).
- **Pitfall:** a filmed scene must not take the person's mouse: `Concentration.Cursor` replaces it.
