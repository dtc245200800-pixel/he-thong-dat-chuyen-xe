const overallStatus = document.querySelector("#overallStatus");
const checkedAt = document.querySelector("#checkedAt");
const serviceList = document.querySelector("#serviceList");
const refreshButton = document.querySelector("#refreshStatus");
const refreshIntervalMs = 15000;
let isChecking = false;

const serviceDescriptions = {
  "Trip API": "Tiếp nhận yêu cầu đặt chuyến và cung cấp API.",
  "Trip Database": "Lưu trữ chuyến xe và hàng đợi outbox của Trip API.",
  "Matching Worker": "Ghép chuyến với tài xế khả dụng.",
  "Notification Service": "Gửi cập nhật trạng thái theo thời gian thực.",
  RabbitMQ: "Message broker chuyển yêu cầu và sự kiện giữa các dịch vụ."
};

const statusLabels = {
  healthy: "Đang hoạt động",
  unhealthy: "Có lỗi phản hồi",
  unreachable: "Không kết nối được",
  timeout: "Phản hồi quá hạn"
};

refreshButton.addEventListener("click", () => checkSystemStatus(true));
document.addEventListener("visibilitychange", () => {
  if (document.visibilityState === "visible") {
    checkSystemStatus();
  }
});
window.setInterval(() => {
  if (document.visibilityState === "visible") {
    checkSystemStatus();
  }
}, refreshIntervalMs);
checkSystemStatus(true);

async function checkSystemStatus(showLoading = false) {
  if (isChecking) {
    return;
  }

  isChecking = true;
  refreshButton.disabled = true;
  if (showLoading) {
    overallStatus.textContent = "Đang kiểm tra…";
    serviceList.replaceChildren(createMessage("Đang kiểm tra các dịch vụ…"));
  }

  try {
    const response = await fetch("/health/services", { cache: "no-store" });
    const result = await response.json();
    overallStatus.textContent = result.status === "healthy"
      ? "Tất cả dịch vụ đang hoạt động"
      : "Cần kiểm tra một số dịch vụ";
    overallStatus.classList.toggle("is-degraded", result.status !== "healthy");
    checkedAt.textContent = `Kiểm tra lúc ${new Date(result.checkedAt).toLocaleString("vi-VN")}`;
    serviceList.replaceChildren(...result.services.map(createServiceCard));
  } catch {
    overallStatus.textContent = "Không kiểm tra được hệ thống";
    overallStatus.classList.add("is-degraded");
    checkedAt.textContent = "Không nhận được phản hồi từ Trip API.";
    serviceList.replaceChildren(createMessage("Vui lòng kiểm tra Trip API rồi thử lại."));
  } finally {
    refreshButton.disabled = false;
    isChecking = false;
  }
}

function createServiceCard(service) {
  const card = document.createElement("article");
  card.className = "service-card";

  const indicator = document.createElement("span");
  indicator.className = `service-indicator is-${service.status}`;
  indicator.setAttribute("aria-hidden", "true");

  const info = document.createElement("div");
  info.className = "service-info";
  const name = document.createElement("h3");
  name.textContent = service.name;
  const description = document.createElement("p");
  description.textContent = serviceDescriptions[service.name] ?? "Thành phần của hệ thống RideFlow.";
  if (service.detail) {
    description.textContent += ` ${service.detail}`;
  }
  info.append(name, description);

  const state = document.createElement("div");
  state.className = `service-state is-${service.status}`;
  const label = document.createElement("strong");
  label.textContent = statusLabels[service.status] ?? service.status;
  const latency = document.createElement("span");
  latency.textContent = service.responseTimeMs === 0 ? "API phản hồi" : `${service.responseTimeMs} ms`;
  state.append(label, latency);

  card.append(indicator, info, state);
  return card;
}

function createMessage(message) {
  const element = document.createElement("p");
  element.className = "empty-state";
  element.textContent = message;
  return element;
}
