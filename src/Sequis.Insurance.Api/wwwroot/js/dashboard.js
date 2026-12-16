/* ==========================================================================
   Sequis Insurance — Application Dashboard (vanilla JS, no build step)
   --------------------------------------------------------------------------
   Talks to:
     GET  /api/dashboard/applications   (public, paginated table feed)
     GET  /api/dashboard/summary        (requires DashboardViewer role)
     GET  /api/applications/{id}        (auth)
     GET  /api/applications/{id}/images (auth)
     POST /api/applications/{id}/images (auth, multipart)
     GET  /api/images/{imageId}         (auth, binary)
     DEL  /api/images/{imageId}         (auth)
   ========================================================================== */

(function () {
  "use strict";

  /* ------------------------------------------------------------- constants */

  var SESSION_KEY = "sequis.session";
  var MAX_UPLOAD_BYTES = 5 * 1024 * 1024;

  var STATUS_META = {
    Submitted: { label: "Submitted", cls: "badge--submitted" },
    Underwriting: { label: "Underwriting", cls: "badge--underwriting" },
    Approved: { label: "Approved", cls: "badge--approved" },
    Rejected: { label: "Rejected", cls: "badge--rejected" }
  };

  /* ------------------------------------------------------------------ utils */

  function $(id) {
    return document.getElementById(id);
  }

  function el(tag, className, text) {
    var node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined && text !== null) node.textContent = text;
    return node;
  }

  function escapeHtml(value) {
    return String(value === null || value === undefined ? "" : value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  var numberFmt = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
  });

  var intFmt = new Intl.NumberFormat("en-US");

  var dateFmt = new Intl.DateTimeFormat("en-GB", {
    day: "2-digit",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
    timeZone: "UTC"
  });

  function formatMoney(value) {
    var n = Number(value);
    return Number.isFinite(n) ? numberFmt.format(n) : "—";
  }

  function formatDate(iso) {
    if (!iso) return "—";
    var d = new Date(iso);
    if (isNaN(d.getTime())) return "—";
    return dateFmt.format(d) + " UTC";
  }

  function formatBytes(bytes) {
    var n = Number(bytes) || 0;
    if (n < 1024) return n + " B";
    if (n < 1024 * 1024) return (n / 1024).toFixed(1) + " KB";
    return (n / (1024 * 1024)).toFixed(2) + " MB";
  }

  function debounce(fn, wait) {
    var timer = null;
    return function () {
      var args = arguments;
      var ctx = this;
      clearTimeout(timer);
      timer = setTimeout(function () {
        fn.apply(ctx, args);
      }, wait);
    };
  }

  /* ---------------------------------------------------------------- session */

  var session = {
    accessToken: null,
    refreshToken: null,
    username: null
  };

  function loadSession() {
    try {
      var raw = window.localStorage.getItem(SESSION_KEY);
      if (!raw) return;
      var parsed = JSON.parse(raw);
      if (parsed && typeof parsed.accessToken === "string") {
        session.accessToken = parsed.accessToken;
        session.refreshToken = parsed.refreshToken || null;
        session.username = parsed.username || null;
      }
    } catch (err) {
      /* corrupt storage — ignore and start anonymous */
      window.localStorage.removeItem(SESSION_KEY);
    }
  }

  function saveSession() {
    try {
      if (session.accessToken) {
        window.localStorage.setItem(SESSION_KEY, JSON.stringify(session));
      } else {
        window.localStorage.removeItem(SESSION_KEY);
      }
    } catch (err) {
      /* storage may be unavailable (private mode) — session stays in memory */
    }
  }

  function clearSession() {
    session.accessToken = null;
    session.refreshToken = null;
    session.username = null;
    saveSession();
  }

  function isAuthenticated() {
    return !!session.accessToken;
  }

  /* -------------------------------------------------------------------- api */

  /**
   * Performs a JSON request. Returns { ok, status, data }.
   * Never throws for HTTP errors — the caller inspects `status`.
   */
  function request(path, options) {
    options = options || {};
    var headers = Object.assign({ Accept: "application/json" }, options.headers || {});

    if (options.auth !== false && session.accessToken) {
      headers.Authorization = "Bearer " + session.accessToken;
    }

    var init = {
      method: options.method || "GET",
      headers: headers,
      credentials: "same-origin"
    };

    if (options.body !== undefined) {
      if (options.body instanceof FormData) {
        init.body = options.body; // browser sets multipart boundary
      } else {
        headers["Content-Type"] = "application/json";
        init.body = JSON.stringify(options.body);
      }
    }

    return fetch(path, init).then(function (response) {
      var contentType = response.headers.get("content-type") || "";

      if (response.status === 204 || response.status === 205) {
        return { ok: response.ok, status: response.status, data: null, response: response };
      }

      if (contentType.indexOf("application/json") === -1) {
        return response.text().then(function (text) {
          return {
            ok: response.ok,
            status: response.status,
            data: text ? { detail: text } : null,
            response: response
          };
        });
      }

      return response.json().then(
        function (data) {
          return { ok: response.ok, status: response.status, data: data, response: response };
        },
        function () {
          return { ok: response.ok, status: response.status, data: null, response: response };
        }
      );
    });
  }

  /** Pulls the first human-readable message out of an RFC 7807 payload. */
  function problemMessage(result, fallback) {
    var body = result && result.data;
    if (body && typeof body === "object") {
      if (body.errors && typeof body.errors === "object") {
        var keys = Object.keys(body.errors);
        if (keys.length) {
          var first = body.errors[keys[0]];
          if (Array.isArray(first) && first.length) return String(first[0]);
          if (typeof first === "string") return first;
        }
      }
      if (typeof body.detail === "string" && body.detail) return body.detail;
      if (typeof body.title === "string" && body.title) return body.title;
    }
    return fallback;
  }

  /**
   * Exchanges the refresh token for a new pair. Resolves to true on success.
   * Used transparently when an access token has expired.
   */
  function refreshSession() {
    if (!session.refreshToken) return Promise.resolve(false);

    return request("/api/auth/refresh", {
      method: "POST",
      auth: false,
      body: { refreshToken: session.refreshToken }
    })
      .then(function (result) {
        if (result.status === 200 && result.data && result.data.accessToken) {
          session.accessToken = result.data.accessToken;
          session.refreshToken = result.data.refreshToken || session.refreshToken;
          saveSession();
          return true;
        }
        clearSession();
        return false;
      })
      .catch(function () {
        return false;
      });
  }

  /**
   * Fetches binary content (image bytes) with the bearer token.
   * `request()` parses JSON/text and therefore consumes the body, so binary
   * payloads need their own path that hands back a Blob.
   */
  function fetchBlob(path) {
    var headers = {};
    if (session.accessToken) headers.Authorization = "Bearer " + session.accessToken;

    function attempt() {
      return fetch(path, { headers: headers, credentials: "same-origin" }).then(function (response) {
        if (!response.ok) return { ok: false, status: response.status, blob: null };
        return response.blob().then(function (blob) {
          return { ok: true, status: response.status, blob: blob };
        });
      });
    }

    return attempt().then(function (result) {
      if (result.status !== 401 || !session.refreshToken) return result;
      return refreshSession().then(function (renewed) {
        if (!renewed) return result;
        headers.Authorization = "Bearer " + session.accessToken;
        return attempt();
      });
    });
  }

  /** GET with a single transparent refresh-and-retry on 401. */
  function authorizedGet(path) {
    return request(path).then(function (result) {
      if (result.status !== 401 || !session.refreshToken) return result;
      return refreshSession().then(function (renewed) {
        if (!renewed) return result;
        return request(path);
      });
    });
  }

  /* ------------------------------------------------------------------ toast */

  function toast(kind, title, text) {
    var host = $("toasts");
    if (!host) return;

    var node = el("div", "toast toast--" + kind);
    var body = el("div");
    body.appendChild(el("div", "toast__title", title));
    if (text) body.appendChild(el("div", "toast__text", text));
    node.appendChild(body);
    host.appendChild(node);

    window.setTimeout(function () {
      node.classList.add("is-leaving");
      window.setTimeout(function () {
        if (node.parentNode) node.parentNode.removeChild(node);
      }, 220);
    }, 4200);
  }

  /* ------------------------------------------------------------------ state */

  var state = {
    page: 1,
    pageSize: 10,
    status: "",
    sort: "createdAt desc",
    search: "",
    totalPages: 1,
    totalCount: 0,
    items: [],
    loading: false,
    lastError: null,
    activeApplication: null,
    objectUrls: []
  };

  /* --------------------------------------------------------------- summary */

  function setCardsLoading(loading) {
    ["cardTotal", "cardSubmitted", "cardUnderwriting", "cardApproved", "cardRejected"].forEach(
      function (id) {
        var node = $(id);
        if (!node) return;
        node.classList.toggle("is-loading", loading);
        node.classList.remove("is-locked");
        if (loading) node.textContent = "—";
      }
    );
  }

  function lockCards(reason) {
    ["cardTotal", "cardSubmitted", "cardUnderwriting", "cardApproved", "cardRejected"].forEach(
      function (id) {
        var node = $(id);
        if (!node) return;
        node.classList.remove("is-loading");
        node.classList.add("is-locked");
        node.textContent = "—";
        node.title = reason || "";
      }
    );
  }

  function renderSummary(summary) {
    var map = {
      cardTotal: summary.total,
      cardSubmitted: summary.submitted,
      cardUnderwriting: summary.underwriting,
      cardApproved: summary.approved,
      cardRejected: summary.rejected
    };

    Object.keys(map).forEach(function (id) {
      var node = $(id);
      if (!node) return;
      node.classList.remove("is-loading", "is-locked");
      node.textContent = intFmt.format(Number(map[id]) || 0);
      node.title = "";
    });
  }

  function showSummaryNotice(kind, title, text) {
    var notice = $("summaryNotice");
    if (!notice) return;
    notice.hidden = false;
    notice.className = "notice notice--" + kind;
    var titleNode = notice.querySelector(".notice__title");
    var textNode = $("summaryNoticeText");
    if (titleNode) titleNode.textContent = title;
    if (textNode) textNode.textContent = text;
  }

  function hideSummaryNotice() {
    var notice = $("summaryNotice");
    if (notice) notice.hidden = true;
  }

  function loadSummary() {
    if (!isAuthenticated()) {
      lockCards("Sign in to view summary figures");
      showSummaryNotice(
        "info",
        "Summary figures are restricted",
        "Sign in with a reviewer account to unlock the summary cards and uploaded documents."
      );
      return Promise.resolve();
    }

    setCardsLoading(true);
    hideSummaryNotice();

    return authorizedGet("/api/dashboard/summary").then(function (result) {
      if (result.status === 200 && result.data) {
        renderSummary(result.data);
        return;
      }

      if (result.status === 401) {
        clearSession();
        updateSessionUi();
        lockCards("Session expired");
        showSummaryNotice(
          "warn",
          "Session expired",
          "Your session has expired. Sign in again to restore the summary figures."
        );
        return;
      }

      if (result.status === 403) {
        lockCards("Your account cannot view summary figures");
        showSummaryNotice(
          "warn",
          "Your account cannot view summary figures",
          "The summary endpoint requires the DashboardViewer role. Accounts created through /api/auth/register only receive the User role."
        );
        return;
      }

      lockCards("Summary unavailable");
      showSummaryNotice(
        "error",
        "Summary unavailable",
        problemMessage(result, "The summary endpoint returned " + result.status + ".")
      );
    });
  }

  /* ------------------------------------------------------------ application */

  function statusBadge(status) {
    var meta = STATUS_META[status] || { label: status || "Unknown", cls: "" };
    return '<span class="badge ' + meta.cls + '">' + escapeHtml(meta.label) + "</span>";
  }

  function renderSkeleton() {
    var body = $("appsBody");
    body.innerHTML = "";
    for (var i = 0; i < Math.min(state.pageSize, 8); i++) {
      var tr = el("tr", "skeleton-row");
      var widths = ["72%", "88%", "58%", "64%", "52%", "76%", "40%"];
      for (var c = 0; c < 7; c++) {
        var td = el("td");
        var bar = el("div", "skeleton-bar");
        bar.style.width = widths[c];
        td.appendChild(bar);
        tr.appendChild(td);
      }
      body.appendChild(tr);
    }
  }

  function renderRows(items) {
    var body = $("appsBody");
    body.innerHTML = "";

    items.forEach(function (app) {
      var tr = el("tr");
      tr.dataset.id = app.id;

      var tdNo = el("td");
      tdNo.appendChild(el("span", "cell-appno", app.applicationNumber));
      tr.appendChild(tdNo);

      var tdName = el("td");
      var nameSpan = el("span", "cell-name", app.customerName);
      nameSpan.title = app.customerName || "";
      tdName.appendChild(nameSpan);
      tr.appendChild(tdName);

      var tdProduct = el("td");
      tdProduct.appendChild(el("span", "cell-product", app.productCode));
      tr.appendChild(tdProduct);

      var tdPremium = el("td", "num");
      tdPremium.appendChild(el("span", "cell-premium", formatMoney(app.premium)));
      tr.appendChild(tdPremium);

      var tdStatus = el("td");
      tdStatus.innerHTML = statusBadge(app.status);
      tr.appendChild(tdStatus);

      var tdDate = el("td");
      tdDate.appendChild(el("span", "cell-date", formatDate(app.createdAt)));
      tr.appendChild(tdDate);

      var tdActions = el("td", "cell-actions");
      var btn = el("button", "btn btn--outline btn--sm", "View");
      btn.type = "button";
      btn.setAttribute("aria-label", "View application " + app.applicationNumber);
      btn.addEventListener("click", function () {
        openDrawer(app);
      });
      tdActions.appendChild(btn);
      tr.appendChild(tdActions);

      body.appendChild(tr);
    });
  }

  function renderPager(pagination) {
    var pager = $("pager");
    var info = $("pagerInfo");
    var pages = $("pagerPages");

    if (!pagination || pagination.totalCount === 0) {
      pager.hidden = true;
      pages.innerHTML = "";
      return;
    }

    pager.hidden = false;

    info.textContent =
      "Showing " +
      intFmt.format(pagination.firstItemNumber) +
      "–" +
      intFmt.format(pagination.lastItemNumber) +
      " of " +
      intFmt.format(pagination.totalCount) +
      " applications";

    pages.innerHTML = "";

    pages.appendChild(navButton("prev", "Previous page", pagination.hasPrevious, function () {
      goToPage(pagination.page - 1);
    }));

    pageWindow(pagination.page, pagination.totalPages).forEach(function (entry) {
      if (entry === "…") {
        pages.appendChild(el("span", "pager__ellipsis", "…"));
        return;
      }
      var btn = el("button", "pager__btn", String(entry));
      btn.type = "button";
      btn.setAttribute("aria-label", "Page " + entry);
      if (entry === pagination.page) {
        btn.classList.add("is-current");
        btn.setAttribute("aria-current", "page");
      } else {
        btn.addEventListener("click", function () {
          goToPage(entry);
        });
      }
      pages.appendChild(btn);
    });

    pages.appendChild(navButton("next", "Next page", pagination.hasNext, function () {
      goToPage(pagination.page + 1);
    }));
  }

  function navButton(kind, label, enabled, onClick) {
    var btn = el("button", "pager__btn");
    btn.type = "button";
    btn.setAttribute("aria-label", label);
    btn.disabled = !enabled;
    btn.innerHTML =
      kind === "prev"
        ? '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M15 18l-6-6 6-6"/></svg>'
        : '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M9 18l6-6-6-6"/></svg>';
    if (enabled) btn.addEventListener("click", onClick);
    return btn;
  }

  /** Compact page list: 1 … 4 5 6 … 20 */
  function pageWindow(current, total) {
    var out = [];
    if (total <= 7) {
      for (var i = 1; i <= total; i++) out.push(i);
      return out;
    }

    out.push(1);
    var start = Math.max(2, current - 1);
    var end = Math.min(total - 1, current + 1);

    if (start > 2) out.push("…");
    for (var p = start; p <= end; p++) out.push(p);
    if (end < total - 1) out.push("…");
    out.push(total);
    return out;
  }

  function showTableState(kind, message) {
    $("emptyState").hidden = kind !== "empty";
    $("errorState").hidden = kind !== "error";
    $("pager").hidden = true;

    if (kind === "empty") {
      $("emptyText").textContent =
        message ||
        "Nothing matches the current filter. Try a different status or clear the filter.";
    }
    if (kind === "error") {
      $("errorText").textContent =
        message || "The API did not respond. Check that the server is running and try again.";
    }
  }

  function clearTableStates() {
    $("emptyState").hidden = true;
    $("errorState").hidden = true;
  }

  function setLive(kind, text) {
    var dot = $("liveDot");
    var label = $("liveText");
    if (dot) dot.dataset.state = kind;
    if (label) label.textContent = text;
  }

  function buildQuery() {
    var params = new URLSearchParams();
    params.set("page", String(state.page));
    params.set("pageSize", String(state.pageSize));
    if (state.status) params.set("status", state.status);
    if (state.search) params.set("search", state.search);
    if (state.sort) params.set("sort", state.sort);
    return params.toString();
  }

  function loadApplications() {
    if (state.loading) return;
    state.loading = true;

    clearTableStates();
    renderSkeleton();
    $("tableCount").textContent = "…";
    $("refreshBtn").disabled = true;
    setLive("idle", "Loading…");

    request("/api/dashboard/applications?" + buildQuery(), { auth: false })
      .then(function (result) {
        if (result.status === 200 && result.data) {
          var items = Array.isArray(result.data.data) ? result.data.data : [];
          var pagination = result.data.pagination || null;

          state.items = items;
          state.totalCount = pagination ? pagination.totalCount : items.length;
          state.totalPages = pagination ? Math.max(1, pagination.totalPages) : 1;

          if (items.length === 0) {
            $("appsBody").innerHTML = "";
            $("tableCount").textContent = "0";
            showTableState("empty");
            setLive("idle", "No records");
            return;
          }

          renderRows(items);
          renderPager(pagination);
          $("tableCount").textContent = intFmt.format(state.totalCount);
          setLive("ok", "Live · updated " + new Date().toLocaleTimeString());
          return;
        }

        if (result.status === 400) {
          $("appsBody").innerHTML = "";
          $("tableCount").textContent = "—";
          showTableState("error", problemMessage(result, "A query parameter was rejected."));
          setLive("error", "Invalid query");
          return;
        }

        $("appsBody").innerHTML = "";
        $("tableCount").textContent = "—";
        showTableState(
          "error",
          problemMessage(result, "The API returned status " + result.status + ".")
        );
        setLive("error", "Request failed (" + result.status + ")");
      })
      .catch(function () {
        $("appsBody").innerHTML = "";
        $("tableCount").textContent = "—";
        showTableState(
          "error",
          "Could not reach the API. Make sure the server is running, then try again."
        );
        setLive("error", "Offline");
      })
      .then(function () {
        state.loading = false;
        $("refreshBtn").disabled = false;
      });
  }

  function goToPage(page) {
    if (page < 1 || page > state.totalPages || page === state.page) return;
    state.page = page;
    loadApplications();
    var panel = document.querySelector(".panel");
    if (panel && panel.scrollIntoView) {
      panel.scrollIntoView({ behavior: "smooth", block: "start" });
    }
  }

  /* ----------------------------------------------------------------- drawer */

  function detailItem(label, value, options) {
    options = options || {};
    var wrap = el("div", "detail-grid__item" + (options.wide ? " detail-grid__item--wide" : ""));
    wrap.appendChild(el("div", "detail-grid__label", label));
    var val = el("div", "detail-grid__value" + (options.mono ? " mono" : ""));
    val.innerHTML = value;
    wrap.appendChild(val);
    return wrap;
  }

  function openDrawer(app) {
    state.activeApplication = app;

    $("drawerEyebrow").textContent = app.applicationNumber || "—";
    $("drawerTitle").textContent = app.customerName || "Application";

    var grid = $("detailGrid");
    grid.innerHTML = "";
    grid.appendChild(detailItem("Application number", escapeHtml(app.applicationNumber), { mono: true }));
    grid.appendChild(detailItem("Status", statusBadge(app.status)));
    grid.appendChild(detailItem("Customer name", escapeHtml(app.customerName), { wide: true }));
    grid.appendChild(detailItem("Product code", escapeHtml(app.productCode), { mono: true }));
    grid.appendChild(detailItem("Premium", formatMoney(app.premium)));
    grid.appendChild(detailItem("Created", formatDate(app.createdAt), { wide: true }));
    grid.appendChild(detailItem("Last updated", formatDate(app.updatedAt), { wide: true }));
    grid.appendChild(detailItem("Application id", escapeHtml(app.id), { mono: true, wide: true }));

    $("thumbs").innerHTML = "";
    $("imageCount").textContent = "0";
    $("fileName").textContent = "No file selected";
    $("uploadBtn").disabled = true;
    $("fileInput").value = "";

    var authed = isAuthenticated();
    $("imagesLock").hidden = authed;
    $("uploader").hidden = !authed;
    $("uploadHint").hidden = !authed;

    openOverlay("drawer");

    if (authed) {
      loadImages(app.id);
    }
  }

  function closeDrawer() {
    closeOverlay("drawer");
    releaseObjectUrls();
    state.activeApplication = null;
  }

  function releaseObjectUrls() {
    state.objectUrls.forEach(function (url) {
      try {
        URL.revokeObjectURL(url);
      } catch (err) {
        /* noop */
      }
    });
    state.objectUrls = [];
  }

  function loadImages(applicationId) {
    var host = $("thumbs");
    host.innerHTML = "";
    host.appendChild(el("div", "hint", "Loading documents…"));

    authorizedGet("/api/applications/" + encodeURIComponent(applicationId) + "/images")
      .then(function (result) {
        host.innerHTML = "";

        if (result.status === 200 && result.data) {
          var images = Array.isArray(result.data.data) ? result.data.data : [];
          $("imageCount").textContent = String(images.length);

          if (images.length === 0) {
            host.appendChild(el("div", "hint", "No documents uploaded for this application yet."));
            return;
          }

          images.forEach(function (image) {
            host.appendChild(imageTile(image));
          });
          return;
        }

        if (result.status === 401 || result.status === 403) {
          $("imagesLock").hidden = false;
          $("uploader").hidden = true;
          $("uploadHint").hidden = true;
          return;
        }

        host.appendChild(
          el("div", "hint", problemMessage(result, "Could not load documents."))
        );
      })
      .catch(function () {
        host.innerHTML = "";
        host.appendChild(el("div", "hint", "Could not load documents."));
      });
  }

  function imageTile(image) {
    var tile = el("div", "thumb");
    var img = el("img");
    img.alt = image.fileName || "Document";
    img.loading = "lazy";
    tile.appendChild(img);

    // The binary endpoint requires a bearer token, so fetch it as a blob.
    fetchBlob(image.contentUrl || "/api/images/" + image.id).then(function (result) {
      if (!result.ok || !result.blob) {
        img.alt = (image.fileName || "Document") + " (preview unavailable)";
        return;
      }
      var url = URL.createObjectURL(result.blob);
      state.objectUrls.push(url);
      img.src = url;
    });

    var bar = el("div", "thumb__bar");
    var name = el("span", "thumb__name", image.fileName || "document");
    name.title = (image.fileName || "") + " · " + formatBytes(image.fileSize);
    bar.appendChild(name);

    var del = el("button", "thumb__del");
    del.type = "button";
    del.setAttribute("aria-label", "Delete " + (image.fileName || "document"));
    del.innerHTML =
      '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round"><path d="M18 6L6 18"/><path d="M6 6l12 12"/></svg>';
    del.addEventListener("click", function () {
      deleteImage(image);
    });
    bar.appendChild(del);

    tile.appendChild(bar);
    return tile;
  }

  function deleteImage(image) {
    if (!window.confirm("Delete " + (image.fileName || "this document") + "?")) return;

    request("/api/images/" + encodeURIComponent(image.id), { method: "DELETE" }).then(function (result) {
      if (result.status === 204) {
        toast("success", "Document deleted", image.fileName || "");
        if (state.activeApplication) loadImages(state.activeApplication.id);
        return;
      }
      if (result.status === 401) {
        toast("error", "Not authorised", "Sign in again to delete documents.");
        return;
      }
      toast("error", "Delete failed", problemMessage(result, "Status " + result.status));
    });
  }

  function uploadImage() {
    var input = $("fileInput");
    var app = state.activeApplication;
    if (!app) return;

    var file = input.files && input.files[0];
    if (!file) {
      toast("info", "No file selected", "Choose a JPG or PNG image first.");
      return;
    }

    if (file.size > MAX_UPLOAD_BYTES) {
      toast("error", "File too large", "Maximum size is 5 MB (this file is " + formatBytes(file.size) + ").");
      return;
    }

    var form = new FormData();
    form.append("file", file, file.name);

    $("uploadBtn").disabled = true;
    $("uploadBtn").textContent = "Uploading…";

    request("/api/applications/" + encodeURIComponent(app.id) + "/images", {
      method: "POST",
      body: form
    })
      .then(function (result) {
        if (result.status === 201) {
          toast("success", "Document uploaded", file.name);
          input.value = "";
          $("fileName").textContent = "No file selected";
          loadImages(app.id);
          return;
        }
        if (result.status === 413) {
          toast("error", "Payload too large", "The server rejected the file (max 5 MB).");
          return;
        }
        if (result.status === 401) {
          toast("error", "Not authorised", "Sign in again to upload documents.");
          return;
        }
        toast("error", "Upload rejected", problemMessage(result, "Status " + result.status));
      })
      .catch(function () {
        toast("error", "Upload failed", "Could not reach the API.");
      })
      .then(function () {
        $("uploadBtn").disabled = !(input.files && input.files[0]);
        $("uploadBtn").textContent = "Upload";
      });
  }

  /* ---------------------------------------------------------------- overlay */

  function openOverlay(id) {
    var node = $(id);
    var scrim = $("scrim");
    if (!node) return;

    scrim.hidden = false;
    // force reflow so the transition runs
    void scrim.offsetWidth;
    scrim.classList.add("is-open");
    node.classList.add("is-open");
    node.setAttribute("aria-hidden", "false");

    var focusable = node.querySelector("button, input, select, textarea, [tabindex]");
    if (focusable) window.setTimeout(function () { focusable.focus(); }, 120);
  }

  function closeOverlay(id) {
    var node = $(id);
    var scrim = $("scrim");
    if (!node) return;

    node.classList.remove("is-open");
    node.setAttribute("aria-hidden", "true");

    var anyOpen = document.querySelector(".drawer.is-open, .modal.is-open");
    if (!anyOpen && scrim) {
      scrim.classList.remove("is-open");
      window.setTimeout(function () {
        if (!document.querySelector(".drawer.is-open, .modal.is-open")) scrim.hidden = true;
      }, 240);
    }
  }

  /* ------------------------------------------------------------------ login */

  function openLogin() {
    $("loginError").hidden = true;
    $("loginError").textContent = "";
    $("loginUsername").value = "";
    $("loginPassword").value = "";
    openOverlay("loginModal");
  }

  function submitLogin() {
    var username = $("loginUsername").value.trim();
    var password = $("loginPassword").value;
    var error = $("loginError");
    var button = $("loginSubmit");

    if (!username || !password) {
      error.textContent = "Enter both username and password.";
      error.hidden = false;
      return;
    }

    button.disabled = true;
    button.textContent = "Signing in…";
    error.hidden = true;

    request("/api/auth/login", {
      method: "POST",
      auth: false,
      body: { username: username, password: password }
    })
      .then(function (result) {
        if (result.status === 200 && result.data && result.data.accessToken) {
          session.accessToken = result.data.accessToken;
          session.refreshToken = result.data.refreshToken || null;
          session.username = (result.data.user && result.data.user.username) || username;
          saveSession();
          updateSessionUi();
          closeOverlay("loginModal");
          toast("success", "Signed in", "Welcome back, " + session.username + ".");
          loadSummary();
          if (state.activeApplication) {
            $("imagesLock").hidden = true;
            $("uploader").hidden = false;
            $("uploadHint").hidden = false;
            loadImages(state.activeApplication.id);
          }
          return;
        }

        if (result.status === 401) {
          error.textContent = "Invalid username or password.";
          error.hidden = false;
          return;
        }

        if (result.status === 429) {
          error.textContent = "Too many attempts. Please wait a minute and try again.";
          error.hidden = false;
          return;
        }

        error.textContent = problemMessage(result, "Sign in failed (status " + result.status + ").");
        error.hidden = false;
      })
      .catch(function () {
        error.textContent = "Could not reach the API.";
        error.hidden = false;
      })
      .then(function () {
        button.disabled = false;
        button.textContent = "Sign in";
      });
  }

  function signOut() {
    var token = session.refreshToken;

    var finish = function () {
      clearSession();
      updateSessionUi();
      lockCards("Signed out");
      loadSummary();
      if (state.activeApplication) {
        $("imagesLock").hidden = false;
        $("uploader").hidden = true;
        $("uploadHint").hidden = true;
        $("thumbs").innerHTML = "";
        $("imageCount").textContent = "0";
      }
      toast("info", "Signed out", "You are back to the public view.");
    };

    if (!token) {
      finish();
      return;
    }

    request("/api/auth/logout", { method: "POST", body: { refreshToken: token } })
      .catch(function () {
        /* logout is idempotent; ignore transport errors */
      })
      .then(finish);
  }

  function updateSessionUi() {
    var chip = $("sessionChip");
    var text = $("sessionChipText");
    var signIn = $("signInBtn");
    var signOutBtn = $("signOutBtn");

    if (isAuthenticated()) {
      chip.dataset.state = "authenticated";
      text.textContent = "Signed in as " + (session.username || "reviewer");
      signIn.hidden = true;
      signOutBtn.hidden = false;
    } else {
      chip.dataset.state = "anonymous";
      text.textContent = "Public view";
      signIn.hidden = false;
      signOutBtn.hidden = true;
    }
  }

  /* ------------------------------------------------------------------ wiring */

  function bindEvents() {
    $("refreshBtn").addEventListener("click", function () {
      loadApplications();
      loadSummary();
    });

    $("retryBtn").addEventListener("click", loadApplications);

    $("clearFilterBtn").addEventListener("click", function () {
      state.status = "";
      state.search = "";
      state.page = 1;
      $("statusFilter").value = "";
      $("searchInput").value = "";
      loadApplications();
    });

    $("statusFilter").addEventListener("change", function (event) {
      state.status = event.target.value;
      state.page = 1;
      loadApplications();
    });

    $("pageSize").addEventListener("change", function (event) {
      var size = parseInt(event.target.value, 10);
      state.pageSize = Number.isFinite(size) && size > 0 ? size : 10;
      state.page = 1;
      loadApplications();
    });

    $("searchInput").addEventListener(
      "input",
      debounce(function (event) {
        state.search = event.target.value.trim();
        state.page = 1;
        loadApplications();
      }, 350)
    );

    $("sortBtn").addEventListener("click", function () {
      state.sort = state.sort === "createdAt desc" ? "createdAt asc" : "createdAt desc";
      $("sortBtn").setAttribute(
        "aria-sort",
        state.sort === "createdAt asc" ? "ascending" : "descending"
      );
      state.page = 1;
      loadApplications();
    });

    $("drawerClose").addEventListener("click", closeDrawer);
    $("scrim").addEventListener("click", function () {
      if (document.querySelector(".modal.is-open")) {
        closeOverlay("loginModal");
        return;
      }
      closeDrawer();
    });

    $("signInBtn").addEventListener("click", openLogin);
    $("noticeSignInBtn").addEventListener("click", openLogin);
    $("loginCancel").addEventListener("click", function () {
      closeOverlay("loginModal");
    });
    $("loginSubmit").addEventListener("click", submitLogin);
    $("loginForm").addEventListener("submit", function (event) {
      event.preventDefault();
      submitLogin();
    });
    $("loginPassword").addEventListener("keydown", function (event) {
      if (event.key === "Enter") {
        event.preventDefault();
        submitLogin();
      }
    });

    $("signOutBtn").addEventListener("click", signOut);

    $("chooseFileBtn").addEventListener("click", function () {
      $("fileInput").click();
    });

    $("fileInput").addEventListener("change", function (event) {
      var file = event.target.files && event.target.files[0];
      $("fileName").textContent = file ? file.name + " · " + formatBytes(file.size) : "No file selected";
      $("uploadBtn").disabled = !file;
    });

    $("uploadBtn").addEventListener("click", uploadImage);

    document.addEventListener("keydown", function (event) {
      if (event.key !== "Escape") return;
      if (document.querySelector(".modal.is-open")) {
        closeOverlay("loginModal");
      } else if (document.querySelector(".drawer.is-open")) {
        closeDrawer();
      }
    });
  }

  /* -------------------------------------------------------------------- boot */

  function boot() {
    loadSession();
    updateSessionUi();
    bindEvents();
    loadSummary();
    loadApplications();
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", boot);
  } else {
    boot();
  }
})();
