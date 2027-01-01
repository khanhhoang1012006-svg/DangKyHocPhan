const state = {
    courses: [],
    registrations: [],
    studentId: 2,
    busy: false
};

const $ = id => document.getElementById(id);

function escapeHtml(value) {
    return String(value ?? "")
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#39;");
}

function notify(message, error = false) {
    const box = $("notice");
    box.textContent = message;
    box.className = error ? "notice error" : "notice";
    box.hidden = false;
    clearTimeout(notify.timer);
    notify.timer = setTimeout(() => { box.hidden = true; }, 6500);
}

async function request(path, options = {}) {
    const response = await fetch(path, options);
    if (response.status === 204) return null;

    const text = await response.text();
    let data;
    try { data = text ? JSON.parse(text) : null; }
    catch { data = text; }

    if (!response.ok) {
        const message = typeof data === "object"
            ? data?.detail || data?.title || data?.message
            : data;
        throw new Error(message || "Yêu cầu thất bại: HTTP " + response.status);
    }
    return data;
}

function listOf(data) {
    if (Array.isArray(data)) return data;
    if (Array.isArray(data?.items)) return data.items;
    return [];
}

function available(course) {
    const capacity = Number(course.capacity ?? 0);
    const registered = Number(course.registered ?? course.registeredCount ?? 0);
    return Number(course.available ?? course.availableSeats ?? (capacity - registered));
}

function activeRegistrations() {
    return state.registrations.filter(r =>
        String(r.status ?? "Active").toLowerCase() === "active");
}

function courseName(id) {
    const course = state.courses.find(c => Number(c.id) === Number(id));
    return course?.name || "Học phần " + id;
}

function refreshUI() {
    const registered = activeRegistrations();

    $("statCourses").textContent = state.courses.length;
    $("statRegistered").textContent = registered.length;
    $("statAvailable").textContent =
        state.courses.filter(c => available(c) > 0).length;

    $("featuredCourses").innerHTML = state.courses.length
        ? state.courses.slice(0, 3).map(c => `
            <div class="featured-item">
                <small>${escapeHtml(c.code)}</small>
                <strong>${escapeHtml(c.name)}</strong>
                <small>Còn ${available(c)} / ${Number(c.capacity ?? 0)} chỗ</small>
            </div>`).join("")
        : '<div class="empty">Không có dữ liệu học phần.</div>';

    const search = $("searchCourse").value.toLowerCase().trim();
    const filtered = state.courses.filter(c =>
        String(c.code ?? "").toLowerCase().includes(search) ||
        String(c.name ?? "").toLowerCase().includes(search));

    $("coursesBody").innerHTML = filtered.length
        ? filtered.map(c => {
            const seats = available(c);
            const enrolled = registered.some(r =>
                Number(r.courseId) === Number(c.id));
            return `<tr>
                <td>${escapeHtml(c.code)}</td>
                <td>${escapeHtml(c.name)}</td>
                <td>${Number(c.capacity ?? 0)}</td>
                <td>${seats}</td>
                <td><span class="pill ${seats <= 0 ? "full" : ""}">
                    ${seats <= 0 ? "Hết chỗ" : "Còn chỗ"}
                </span></td>
                <td>
                    <button class="action-button" data-register="${Number(c.id)}"
                        ${seats <= 0 || enrolled || state.busy ? "disabled" : ""}>
                        ${enrolled ? "Đã đăng ký" : "Đăng ký"}
                    </button>
                </td>
            </tr>`;
        }).join("")
        : '<tr><td colspan="6" class="empty">Không tìm thấy học phần.</td></tr>';

    $("registrationsBody").innerHTML = registered.length
        ? registered.map(r => `<tr>
            <td>${Number(r.id)}</td>
            <td>${escapeHtml(state.courses.find(c => Number(c.id) === Number(r.courseId))?.code ?? r.courseId)}</td>
            <td>${escapeHtml(courseName(r.courseId))}</td>
            <td><span class="pill">Đã đăng ký</span></td>
            <td><button class="action-button danger"
                data-cancel="${Number(r.id)}" ${state.busy ? "disabled" : ""}>
                Hủy đăng ký
            </button></td>
        </tr>`).join("")
        : '<tr><td colspan="5" class="empty">Sinh viên chưa đăng ký học phần nào.</td></tr>';
}

async function loadData() {
    const [courses, registrations] = await Promise.all([
        request("/api/courses"),
        request(`/api/students/${state.studentId}/registrations`)
    ]);
    state.courses = listOf(courses);
    state.registrations = listOf(registrations);
    refreshUI();
}

async function changeRegistration(path, method, body) {
    if (state.busy) return;
    state.busy = true;
    refreshUI();

    try {
        const options = { method };
        if (body) {
            options.headers = { "Content-Type": "application/json" };
            options.body = JSON.stringify(body);
        }
        await request(path, options);
        await loadData();
        notify(method === "DELETE"
            ? "Đã hủy đăng ký học phần."
            : "Đăng ký học phần thành công!");
    } catch (error) {
        notify(error.message, true);
        try { await loadData(); } catch {}
    } finally {
        state.busy = false;
        refreshUI();
    }
}

function showView(id) {
    document.querySelectorAll(".view").forEach(el => {
        el.hidden = el.id !== id;
    });
    document.querySelectorAll(".nav-item").forEach(el => {
        el.classList.toggle("active", el.dataset.view === id);
    });
    const titles = {
        dashboard: "Tổng quan học phần",
        courses: "Đăng ký học phần",
        "my-courses": "Học phần của tôi"
    };
    $("pageTitle").textContent = titles[id];
    $("currentPage").textContent = titles[id];
}

async function connectSignalR() {
    if (!window.signalR) {
        $("connection").textContent = "Không tải được SignalR JS";
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/courses")
        .withAutomaticReconnect()
        .build();

    connection.on("CapacityChanged", async event => {
        try {
            await loadData();
            notify(`Sức chứa học phần ${event.courseId} vừa được cập nhật.`);
        } catch (error) {
            console.warn("Reload error", error);
        }
    });

    connection.onreconnecting(() => {
        $("connection").classList.remove("online");
        $("connection").textContent = "Đang kết nối lại...";
    });

    connection.onreconnected(() => {
        $("connection").classList.add("online");
        $("connection").textContent = "SignalR trực tuyến";
        loadData().catch(console.warn);
    });

    connection.onclose(() => {
        $("connection").classList.remove("online");
        $("connection").textContent = "SignalR mất kết nối";
    });

    try {
        await connection.start();
        $("connection").classList.add("online");
        $("connection").textContent = "SignalR trực tuyến";
    } catch (error) {
        $("connection").textContent = "SignalR chưa kết nối";
        console.warn(error);
    }
}

document.querySelectorAll("[data-view]").forEach(button =>
    button.addEventListener("click", () => showView(button.dataset.view)));

document.querySelectorAll("[data-go]").forEach(button =>
    button.addEventListener("click", () => showView(button.dataset.go)));

$("exploreButton").addEventListener("click", () => showView("courses"));
$("searchCourse").addEventListener("input", refreshUI);
$("refreshButton").addEventListener("click", () =>
    loadData().catch(e => notify(e.message, true)));

$("studentId").addEventListener("change", async event => {
    const value = Number(event.target.value);
    if (!Number.isInteger(value) || value < 1) {
        notify("Mã sinh viên phải là số nguyên dương.", true);
        return;
    }
    state.studentId = value;
    try { await loadData(); }
    catch (error) { notify(error.message, true); }
});

document.addEventListener("click", async event => {
    const register = event.target.closest("[data-register]");
    const cancel = event.target.closest("[data-cancel]");

    if (register) {
        await changeRegistration("/api/registrations", "POST", {
            studentId: state.studentId,
            courseId: Number(register.dataset.register),
            operationId: crypto.randomUUID()
        });
    }

    if (cancel) {
        if (!confirm("Bạn chắc chắn muốn hủy học phần này?")) return;
        await changeRegistration(
            "/api/registrations/" + Number(cancel.dataset.cancel),
            "DELETE"
        );
    }
});

(async () => {
    try { await loadData(); }
    catch (error) { notify(error.message, true); }
    await connectSignalR();
})();
