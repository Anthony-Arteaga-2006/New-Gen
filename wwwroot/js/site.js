document.addEventListener("DOMContentLoaded", () => {
    // 1. MARCAR ENLACE ACTIVO EN EL SIDEBAR SEGÚN LA URL ACTUAL
    const currentPath = window.location.pathname.toLowerCase();
    document.querySelectorAll(".cm-nav-link").forEach(link => {
        const href = link.getAttribute("href")?.toLowerCase();
        if (href && (currentPath === href || (href !== "/" && currentPath.startsWith(href)))) {
            link.classList.add("active");
        }
    });

    // 2. ANIMACIÓN DE ENTRADA ESCALONADA PARA TARJETAS Y PANELES
    const animatedItems = document.querySelectorAll(
        ".cm-hero, .cm-kpi-grad-blue, .cm-kpi-grad-purple, .cm-kpi-grad-green, .cm-card-clean, .cm-auth-card"
    );
    animatedItems.forEach((el, index) => {
        el.style.opacity = "0";
        el.style.transform = "translateY(16px)";
        el.style.transition = "opacity 0.45s ease, transform 0.45s ease";

        setTimeout(() => {
            el.style.opacity = "1";
            el.style.transform = "translateY(0)";
        }, 70 * index);
    });

    // 3. CONTADORES NUMÉRICOS ANIMADOS EN TARJETAS KPI
    document.querySelectorAll(".cm-counter").forEach(counter => {
        const rawText = counter.textContent.trim();
        const isPercent = rawText.includes("%");
        const target = parseFloat(rawText.replace("%", "")) || 0;

        if (target === 0) return;

        const duration = 900;
        const startTime = performance.now();

        function updateCounter(now) {
            const elapsed = now - startTime;
            const progress = Math.min(elapsed / duration, 1);
            const ease = 1 - Math.pow(1 - progress, 4);
            const currentVal = target * ease;

            counter.textContent = isPercent
                ? `${currentVal.toFixed(2)} %`
                : Math.round(currentVal).toString();

            if (progress < 1) {
                requestAnimationFrame(updateCounter);
            } else {
                counter.textContent = rawText;
            }
        }

        requestAnimationFrame(updateCounter);
    });

    // 4. MOSTRAR / OCULTAR CONTRASEÑA EN LOGIN Y REGISTRO
    document.querySelectorAll(".cm-toggle-password").forEach(btn => {
        btn.addEventListener("click", () => {
            const input = btn.closest(".input-group")?.querySelector("input");
            const icon = btn.querySelector("i");
            if (!input) return;

            if (input.type === "password") {
                input.type = "text";
                icon?.classList.replace("bi-eye-slash", "bi-eye");
            } else {
                input.type = "password";
                icon?.classList.replace("bi-eye", "bi-eye-slash");
            }
        });
    });

    // 5. FILTRO INSTANTÁNEO EN TABLAS DESDE EL BUSCADOR SUPERIOR
    const topSearch = document.querySelector(".cm-search");
    if (topSearch) {
        topSearch.addEventListener("input", e => {
            const term = e.target.value.toLowerCase().trim();
            const rows = document.querySelectorAll("table tbody tr");
            rows.forEach(row => {
                const text = row.textContent.toLowerCase();
                row.style.display = text.includes(term) ? "" : "none";
            });
        });
    }

    // 6. EFECTO DE CARGA EN BOTONES AL ENVIAR FORMULARIOS
    document.querySelectorAll("form").forEach(form => {
        form.addEventListener("submit", () => {
            const submitBtn = form.querySelector("button[type='submit']");
            if (submitBtn && !submitBtn.disabled) {
                submitBtn.disabled = true;
                submitBtn.innerHTML = `<span class="spinner-border spinner-border-sm me-2" role="status"></span>Procesando...`;
            }
        });
    });
});