# van-hanh – tập lệnh vận hành VPS (04/12/2026)

Cài lên VPS: `sudo install -d -m 755 /opt/aitomonitoring/van-hanh && sudo install -m 755 trien-khai/van-hanh/*.sh /opt/aitomonitoring/van-hanh/` (chạy trong thư mục mã nguồn của commit).

Quy trình triển khai commit `<h>` (mã nguồn đã giải nén ở `/opt/aitomonitoring/src/<h>`, image đã build `aitomonitoring/api:<h>`):

1. `sudo bash /opt/aitomonitoring/van-hanh/kiem-thu-tich-hop.sh <h> "<bộ lọc>"` – kiểm thử tích hợp (tùy thay đổi).
2. `sudo bash /opt/aitomonitoring/van-hanh/sao-luu-truoc-trien-khai.sh <h>` – sao lưu CSDL + .env, tự giữ 8 bản dump / 10 bản .env.bak mới nhất.
3. `sudo bash /opt/aitomonitoring/van-hanh/doi-tag.sh <h>` – đổi API_TAG, khởi động lại api + geoconvert-worker + damsafe-worker. API (hoặc thu-nhan khi có `--thu-nhan`) không healthy sau thời gian chờ → **tự quay lại thẻ cũ**, khởi động lại bản cũ, thoát mã 6 (RS-16).
4. `sudo docker builder prune -af --filter until=1h`.
