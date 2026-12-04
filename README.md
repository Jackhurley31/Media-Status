# 🎬 Media Status (Media Control App)

Media Status is a lightweight frontend media library manager built in C# WinForms for VLC Media Player. It brings modern TV show organization, season tracking, per-user progress logging, and automatic metadata fetching to local media libraries.

Drop the `.exe` inside your media folder and run it to build your library and start watching.

## ✨ Features

* 📺 **VLC Integration:** Powered by VLC's playback engine with automatic window and display positioning.
* 📂 **Smart Library Views:** Group shows into Seasons, Movies, and dynamic lists like **Continue**, **Recently Added**, and **Watched**.
* ⏳ **Watch State & Progress Tracking:** Remembers exact playback timestamps and supports multi-user profile switching.
* 🖼️ **Automated Poster Art:** Fetches series and movie artwork on the fly via the TVmaze API and TMDb API.
* 🏷️ **Auto-Rename Tooling:** Automatically standardizes episode file titles into clean `S01E01` patterns.
* 💤 **Power Action Timer:** Schedule PC Shutdown, Sleep, Hibernate, or App Close upon video or queue completion.
* 🌙 **Immersive Dark Theme:** Built-in dark mode with flexible UI font scaling.

---

🔑 API Keys

TV show metadata works out of the box using the TVMaze API.

Film metadata and poster artwork require a free TMDb API key. Users can obtain their own free key from TMDb and configure it within Options → TMDb API Key.
(Or click the (https://www.themoviedb.org/)

Media Status does not include or distribute TMDb API keys.




## ☕ Support the Developer

If you find **Media Status** useful and want to support ongoing development, consider buying me a tea!

(Buy Me A tea  (https://ko-fi.com/jackhurley)

(Or click the **Support** button inside the app UI!)



🛠️ Built With

* **C# / .NET / WinForms**
* **VLC Media Player** (HTTP requests & process management)
* **TVmaze API & TMDb API**

* **This product uses the TVmaze API but is not endorsed or certified by TVmaze.**
* **This product uses the TMDB API but is not endorsed or certified by TMDB.**

[![](https://img.shields.io/github/v/release/Jackhurley31/Media-Status?label=Download%20Latest%20Release&style=for-the-badge)](https://github.com/Jackhurley31/Media-Status/releases/latest)
