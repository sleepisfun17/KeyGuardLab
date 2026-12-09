# KeyGuard Lab

[English](README.md) · **Bahasa Indonesia**

**Alpha · Windows x64**

Huruf **S** kadang muncul dua kali padahal tombolnya cuma ditekan sekali? Itu namanya *chatter*. KeyGuard Lab bantu kamu cari tombol yang bermasalah, lihat seberapa sering tiap tombol dipakai, dan atur filter per tombol. Kalau keyboard kamu hot-swappable, heatmap juga bisa bantu cari tombol yang jarang dipakai untuk tukar switch.

[**Download installer Windows x64**](https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.1.1-alpha.1/KeyGuardLab-0.1.1-alpha.1-win-x64-setup.exe) · [Lihat rilis alpha v0.1.1-alpha.1](https://github.com/sleepisfun17/KeyGuardLab/releases/tag/v0.1.1-alpha.1)

![Tampilan KeyGuard Lab dengan heatmap keyboard dan detail tombol S](docs/images/keyguard-dashboard.png)

*Screenshot ini pakai data contoh.*

## Mulai pakai

Download installer di atas, jalankan file `.exe`, lalu buka **KeyGuard Lab** dari menu Start. .NET sudah ikut di installer.

Aplikasi langsung jalan dengan profil terakhir. Profil bawaan mulai dari **0 ms** per tombol, jadi kamu bisa lihat datanya dulu sebelum mulai memblokir chatter. Tampilan awal pakai **All Time**.

## Cara baca heatmap

Pilih layout yang sesuai dengan keyboard kamu. Ada **65%**, **75%**, **TKL**, **96%**, dan **Full-Size**. Angka dan warna ikut berubah sesuai profil dan rentang waktu yang dipilih.

- **Biru dan angka** menunjukkan seberapa sering tombol dipakai. Makin terang, makin sering dipakai.
- **Garis merah** muncul kalau KeyGuard pernah memblokir chatter pada tombol itu dalam rentang yang dipilih.
- **Titik kuning** berarti ada saran debounce yang bisa kamu coba.
- **Sudut ungu muda** berarti debounce tombol itu di atas 0 ms pada profil aktif. Arahkan kursor ke tombol untuk melihat nilainya.

Arahkan kursor ke tombol untuk lihat angka pastinya, atau klik untuk buka **Key Inspector**. Panel ini menampilkan jumlah input, jumlah yang diblokir, dan grafik jedanya dari semua riwayat profil itu. Kalau mau lihat input terbaru, **Live Chatter Tester** menampilkan jeda sampai 120 ms dengan status **Passed** atau **Blocked**.

Kalau tombol di heatmap berkedip saat kamu mengetik, efeknya bisa dimatikan lewat **Highlight key presses on the heatmap** di Settings.

## Atur debounce

1. Coba tekan tombol yang bermasalah satu per satu di Notepad. Perhatikan apakah satu kali tekan bikin huruf muncul dua kali.
2. Di **Key Inspector**, pilih **Apply suggestion** kalau ada saran, atau geser nilai debounce dari **0 sampai 120 ms**.
3. Coba ketik seperti biasa. Cek apakah input ganda berkurang dan dua kali tekan yang disengaja masih terbaca.

Misalnya, kalau S disetel ke **40 ms**, filter memblokir input S berikutnya jika masuk kurang dari 40 ms setelah tombol dilepas. Tekanan pertama dan pengulangan saat tombol ditahan tetap jalan. Buat gaming, pakai **0 ms** untuk tombol yang normal dan nilai serendah mungkin yang masih bisa mengatasi chatter.

**Auto-Detect Assistant** mulai memberi saran setelah ada minimal lima jeda 35 ms atau kurang. Kalau kamu sempat sengaja menekan tombol cepat-cepat dan sarannya jadi kurang pas, pilih **Reset Auto-Detect**. Saran berikutnya pakai data baru, sementara riwayat tombol, grafik, dan nilai debounce tetap tersimpan.

Kalau tombol kadang masih tidak terbaca saat ditekan pelan dengan filter dijeda, coba bandingkan dengan tombol lain di Notepad lokal. KeyGuard hanya bisa menyaring input yang sampai ke Windows.

## Profil dan riwayat

Pakai profil **Typing** buat kerja dan **Gaming** buat main, atau bikin profil sendiri di Settings. Kalau mau bawa pengaturan ke PC lain, pakai **Settings → Profiles → Export active profile**, lalu pilih **Import profile** di PC tujuan. Untuk simpan statistik, pakai **Export report** dan pilih JSON atau CSV.

Pengaturan dan riwayat disimpan di `%LOCALAPPDATA%\KeyGuardLab`. File `settings.json` berisi profil dan pengaturan aplikasi. File `health.db` menyimpan hitungan tombol, chatter yang diblokir, dan jeda. Data ini tetap ada setelah build ulang atau uninstall.

## Startup, tray, dan game

- **Start with Windows** menjalankan KeyGuard saat login. Aplikasi mulai dalam keadaan minimized di taskbar dengan filter aktif.
- **Minimize to tray when closing or minimizing** menyembunyikan aplikasi ke tray sambil tetap menjalankan filter. Dari tray, kamu bisa buka jendela, ganti profil, jeda filter, atau pilih **Exit**.
- **Game Auto-Bypass** menjeda filter dan pencatatan saat game dari daftar sedang aktif. Daftar game bisa diubah di Settings.
- Tekan **Ctrl+Alt+Shift+F10** untuk menghentikan filter dalam keadaan darurat.

### Kalau pakai Remote Desktop

Jalankan KeyGuard di PC tempat keyboard kamu terhubung. Kalau pakai Remote Desktop Connection bawaan Windows (`mstsc.exe`), aktifkan **Settings → Remote Desktop → Re-arm filter for Remote Desktop Connection**. Untuk cek hasilnya, tekan tombol di Notepad pada PC remote dan bandingkan dengan **Live Chatter Tester** di PC lokal. Mode layar penuh dengan Alt+Tab di sisi remote sudah diuji pada klien bawaan Windows.

### Overlay buat OBS

Nyalakan **Show keyboard overlay** di Settings atau lewat tray. Overlay menampilkan tombol yang sedang ditekan. Kamu bisa atur ukuran, transparansi, dan posisinya.

- **Display Capture.** Biarkan **Solid background for recording** mati supaya overlay tetap transparan.
- **Game Capture.** Nyalakan **Solid background for recording**. Tambahkan **KeyGuard Keyboard Overlay** sebagai sumber **Window Capture** di atas sumber game, lalu pakai **Color Key** dengan warna magenta (`#FF00FF`).

Overlay masih bisa menampilkan tombol saat filter dijeda atau saat Auto-Bypass aktif. Tekanan selama itu tidak masuk ke riwayat.

## Build sendiri

Pakai .NET 10 SDK yang sesuai dengan [global.json](global.json), lalu jalankan perintah ini dari folder repo.

```powershell
dotnet build KeyGuardLab.sln -c Release
dotnet test --solution KeyGuardLab.sln --configuration Release --no-build
```

Klik dua kali [publish.bat](publish.bat) untuk bikin EXE dan memperbarui **KeyGuard Lab.lnk** di folder utama. Setelah build berhasil, skrip menutup KeyGuard dengan normal sebelum mengganti EXE. Kalau masih pakai versi lama yang belum bisa ditutup otomatis, pilih **Exit** dari tray sekali.

Kalau mau bikin installer, pasang [Inno Setup](https://jrsoftware.org/inno-setup/downloads) di PC build, lalu jalankan perintah ini. Kalau `ISCC.exe` belum ada di `PATH`, pakai `-InnoCompiler` dan isi dengan lokasi lengkap `ISCC.exe`.

```powershell
.\installer\build-installer.ps1 -Version 0.1.1-alpha.1
```

File installer ada di `installer/bin`. Kode filternya ada di [KeyGuard.Core](src/KeyGuard.Core/), tampilan dan penyimpanan data ada di [KeyGuard.App](src/KeyGuard.App/), dan tesnya ada di [KeyGuard.Tests](tests/KeyGuard.Tests/).

## Lisensi

Kode KeyGuard Lab pakai [Lisensi MIT](LICENSE). Library pihak ketiga tetap pakai lisensi masing-masing.
