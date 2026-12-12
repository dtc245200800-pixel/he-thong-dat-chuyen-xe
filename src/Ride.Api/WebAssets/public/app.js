const passengerInput = document.querySelector("#passengerId");
const connectButton = document.querySelector("#connectButton");
const connectionBadge = document.querySelector("#connectionBadge");
const connectionText = document.querySelector("#connectionText");
const tripForm = document.querySelector("#tripForm");
const bookButton = document.querySelector("#bookButton");
const driversList = document.querySelector("#driversList");
const tripHistory = document.querySelector("#tripHistory");
const tripDetail = document.querySelector("#tripDetail");
const detailContent = document.querySelector("#detailContent");
const toast = document.querySelector("#toast");

let activePassengerId = null;
let selectedTrip = null;
let toastTimer;
let passengerConnectionPromise = null;

const connection = new signalR.HubConnectionBuilder()
  .withUrl(window.rideConfig.notificationHubUrl)
  .withAutomaticReconnect()
  .build();

connection.on("TripStatusChanged", async (event) => {
  const driverText = event.driverName ? ` · tài xế ${event.driverName}` : "";
  showToast(`Chuyến xe đã chuyển sang ${event.status}${driverText}.`);
  await Promise.all([loadHistory(true), loadDrivers(true)]);
  if (selectedTrip?.id === event.tripId) {
    await loadTripDetails(event.tripId, true);
  }
});

connection.onreconnecting(() => setConnectionState("connecting"));
connection.onreconnected(async () => {
  setConnectionState("connected");
  if (activePassengerId) {
    await connection.invoke("JoinPassenger", activePassengerId);
    await loadHistory(true);
  }
});
connection.onclose(() => setConnectionState("disconnected"));

window.setInterval(() => {
  if (activePassengerId) loadDrivers(true);
}, 5000);

connectButton.addEventListener("click", async () => {
  try {
    await connectPassenger();
    showToast("Đã kết nối. Trạng thái chuyến xe sẽ được cập nhật trực tiếp.");
  } catch (error) {
    showToast(error.message, true);
  }
});
document.querySelector("#refreshDriversButton").addEventListener("click", () => loadDrivers());
document.querySelector("#refreshHistoryButton").addEventListener("click", () => loadHistory());
document.querySelector("#closeDetailButton").addEventListener("click", () => {
  tripDetail.hidden = true;
  selectedTrip = null;
});

tripForm.addEventListener("submit", async (event) => {
  event.preventDefault();
  bookButton.disabled = true;
  try {
    await connectPassenger();
    const trip = await api("/trips", {
      method: "POST",
      body: JSON.stringify({
        passengerId: activePassengerId,
        pickup: document.querySelector("#pickup").value.trim(),
        dropoff: document.querySelector("#dropoff").value.trim()
      })
    });
    document.querySelector("#pickup").value = "";
    document.querySelector("#dropoff").value = "";
    showToast("Đã nhận yêu cầu chuyến xe. Đang tìm tài xế phù hợp.");
    await Promise.all([loadTripDetails(trip.id), loadHistory(true), loadDrivers(true)]);
  } catch (error) {
    showToast(error.message, true);
  } finally {
    bookButton.disabled = false;
  }
});

function connectPassenger() {
  if (!passengerConnectionPromise) {
    passengerConnectionPromise = connectPassengerCore().finally(() => {
      passengerConnectionPromise = null;
    });
  }
  return passengerConnectionPromise;
}

async function connectPassengerCore() {
  const passengerId = passengerInput.value.trim();
  if (!passengerId) {
    passengerInput.focus();
    throw new Error("Vui lòng nhập mã hành khách trước.");
  }

  if (connection.state === signalR.HubConnectionState.Disconnected) {
    setConnectionState("connecting");
    try {
      await connection.start();
    } catch (error) {
      setConnectionState("disconnected");
      throw new Error(`Không kết nối được dịch vụ thông báo: ${error.message}`);
    }
  }

  if (activePassengerId && activePassengerId !== passengerId) {
    await connection.invoke("LeavePassenger", activePassengerId);
  }

  if (activePassengerId !== passengerId) {
    await connection.invoke("JoinPassenger", passengerId);
    activePassengerId = passengerId;
  }

  setConnectionState("connected");
  await loadHistory(true);
}

async function loadDrivers(quiet = false) {
  try {
    const drivers = await api("/drivers/available");
    driversList.replaceChildren();
    if (drivers.length === 0) {
      driversList.append(createEmptyState("Hiện chưa có tài xế khả dụng."));
      return;
    }

    for (const driver of drivers) {
      const card = document.createElement("article");
      card.className = "driver-card";

      const avatar = document.createElement("span");
      avatar.className = "driver-avatar";
      avatar.textContent = driver.name.slice(0, 1);

      const info = document.createElement("div");
      info.className = "driver-info";
      const name = document.createElement("p");
      name.className = "driver-name";
      name.textContent = driver.name;
      const vehicle = document.createElement("p");
      vehicle.className = "driver-vehicle";
      vehicle.textContent = driver.vehicle;
      info.append(name, vehicle);

      const availability = document.createElement("span");
      availability.className = "available-label";
      availability.textContent = "Sẵn sàng";
      card.append(avatar, info, availability);
      driversList.append(card);
    }
  } catch (error) {
    driversList.replaceChildren(createEmptyState("Không tải được danh sách tài xế."));
    if (!quiet) showToast(error.message, true);
  }
}

async function loadHistory(quiet = false) {
  if (!activePassengerId) {
    return;
  }

  try {
    const trips = await api(`/users/${encodeURIComponent(activePassengerId)}/trips`);
    tripHistory.replaceChildren();
    if (trips.length === 0) {
      tripHistory.append(createEmptyState("Bạn chưa có chuyến xe nào."));
      return;
    }

    for (const trip of trips) {
      tripHistory.append(createTripRow(trip));
    }
  } catch (error) {
    if (!quiet) showToast(error.message, true);
  }
}

function createTripRow(trip) {
  const row = document.createElement("article");
  row.className = "trip-row";
  const route = document.createElement("div");
  route.className = "trip-route";

  const pickup = document.createElement("p");
  pickup.className = "trip-location";
  pickup.textContent = `●  ${trip.pickup}`;
  const dropoff = document.createElement("p");
  dropoff.className = "trip-location";
  dropoff.textContent = `■  ${trip.dropoff}`;
  route.append(pickup, dropoff);

  const actions = document.createElement("div");
  actions.className = "trip-row-actions";
  const status = document.createElement("span");
  status.className = `status-pill status-${trip.status.toLowerCase()}`;
  status.textContent = trip.status;
  const details = document.createElement("button");
  details.className = "details-link";
  details.type = "button";
  details.textContent = "Chi tiết";
  details.addEventListener("click", () => loadTripDetails(trip.id));
  actions.append(status, details);

  row.append(route, actions);
  return row;
}

async function loadTripDetails(tripId, quiet = false) {
  try {
    const trip = await api(`/trips/${encodeURIComponent(tripId)}`);
    selectedTrip = trip;
    tripDetail.hidden = false;
    document.querySelector("#detailTitle").textContent = `Chuyến ${trip.id.slice(0, 8)}`;
    detailContent.replaceChildren();

    const grid = document.createElement("div");
    grid.className = "detail-grid";
    grid.append(
      createDetailItem("Trạng thái", trip.status),
      createDetailItem("Tài xế", trip.driverName ?? "Đang tìm tài xế"),
      createDetailItem("Điểm đón", trip.pickup),
      createDetailItem("Điểm đến", trip.dropoff),
      createDetailItem("Thời gian đặt", new Date(trip.requestedAt).toLocaleString("vi-VN")),
      createDetailItem("Mã chuyến", trip.id)
    );
    detailContent.append(grid);

    const actions = document.createElement("div");
    actions.className = "detail-actions";
    for (const [status, label] of availableActions(trip.status)) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = `button ${status === "Cancelled" ? "button-danger" : "button-secondary"}`;
      button.textContent = label;
      button.addEventListener("click", () => updateTripStatus(trip.id, status));
      actions.append(button);
    }
    if (actions.childElementCount > 0) detailContent.append(actions);
    tripDetail.scrollIntoView({ behavior: "smooth", block: "nearest" });
  } catch (error) {
    if (!quiet) showToast(error.message, true);
  }
}

function createDetailItem(label, value) {
  const item = document.createElement("div");
  item.className = "detail-item";
  const title = document.createElement("span");
  title.className = "detail-label";
  title.textContent = label;
  const content = document.createElement("span");
  content.className = "detail-value";
  content.textContent = value;
  item.append(title, content);
  return item;
}

function availableActions(status) {
  switch (status) {
    case "Requested":
      return [["Cancelled", "Hủy chuyến"]];
    case "Matched":
      return [["InProgress", "Bắt đầu chuyến"], ["Cancelled", "Hủy chuyến"]];
    case "InProgress":
      return [["Completed", "Hoàn tất chuyến"], ["Cancelled", "Hủy chuyến"]];
    default:
      return [];
  }
}

async function updateTripStatus(tripId, status) {
  try {
    await api(`/trips/${encodeURIComponent(tripId)}/status`, {
      method: "PATCH",
      body: JSON.stringify({ status })
    });
    showToast(`Đã cập nhật trạng thái chuyến: ${status}.`);
    await Promise.all([loadTripDetails(tripId, true), loadHistory(true), loadDrivers(true)]);
  } catch (error) {
    showToast(error.message, true);
  }
}

async function api(path, options = {}) {
  const response = await fetch(path, {
    ...options,
    headers: {
      ...(options.body ? { "Content-Type": "application/json" } : {}),
      ...options.headers
    }
  });
  const body = await response.json().catch(() => null);
  if (!response.ok) {
    throw new Error(body?.detail ?? body?.title ?? body?.error ?? `Yêu cầu thất bại (${response.status}).`);
  }
  return body;
}

function createEmptyState(message) {
  const element = document.createElement("p");
  element.className = "empty-state";
  element.textContent = message;
  return element;
}

function setConnectionState(state) {
  connectionBadge.classList.toggle("is-connected", state === "connected");
  connectionBadge.classList.toggle("is-connecting", state === "connecting");
  connectionText.textContent = state === "connected"
    ? "Đang nhận cập nhật"
    : state === "connecting"
      ? "Đang kết nối…"
      : "Chưa kết nối";
}

function showToast(message, isError = false) {
  window.clearTimeout(toastTimer);
  toast.textContent = message;
  toast.classList.toggle("is-error", isError);
  toast.classList.add("is-visible");
  toastTimer = window.setTimeout(() => toast.classList.remove("is-visible"), 4200);
}

loadDrivers(true);
