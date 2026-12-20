// WEB-01 (AITOGY-GSM-WEB-R01): SPA chạy dưới /app/ (vite base) – trang giới thiệu tĩnh chiếm gốc «/».
// Tệp trong public/ (logo, bộ tri thức Trợ lý, Cesium) luôn ghép theo gốc ứng dụng, không gõ cứng «/tên-tệp».
export const coSo = (p: string) => import.meta.env.BASE_URL + p.replace(/^\/+/, '')
