(() => {
    const button = document.getElementById("sendCode");
    const status = document.getElementById("codeFeedback");
    const label = button.textContent;
    let waiting = false;
    const code = document.getElementById("Code");
    const form = button.form;

    // Colour the message so errors and successes are easy to tell apart.
    function say(text, kind) {
        status.textContent = text;
        status.classList.toggle("is-good", kind === "good");
        status.classList.toggle("is-bad", kind === "bad");
    }

    // Live format checks. Each field with data-format shows what is wrong as the person types.
    const webmail = /^[a-z0-9_+%-]+(\.[a-z0-9_+%-]+)*@iskolarngbayan\.pup\.edu\.ph$/i;
    const gmail = /^[a-z0-9]+(\.[a-z0-9]+)*(\+[a-z0-9._-]+)?@gmail\.com$/i;
    const number = /^\d{4}-\d{5}-[a-z]{2}-\d$/i;
    const isWebmail = (v) => /@iskolarngbayan\.pup\.edu\.ph$/i.test(v);
    const rules = {
        webmail: (v) => webmail.test(v) ? "" : "The webmail must end with @iskolarngbayan.pup.edu.ph",
        gmail: (v) => isWebmail(v) ? "Use your personal Gmail here, not your PUP webmail." :
            gmail.test(v) ? "" : "Enter a personal Gmail address, like name@gmail.com.",
        login: (v) => isWebmail(v) ? "Do not use your PUP webmail. Use your personal Gmail or student number." :
            gmail.test(v) || number.test(v) ? "" : "Enter your Gmail (name@gmail.com) or student number (2025-04611-MN-0).",
        email: (v) => /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(v) ? "" : "Enter a valid email address."
    };
    function check(input) {
        const hint = input.closest("label, .field")?.querySelector("[data-format-hint]");
        const value = input.value.trim();
        const problem = value ? rules[input.dataset.format](value) : "";
        input.setCustomValidity(problem);
        input.classList.toggle("is-invalid", !!problem);
        if (hint) {
            hint.dataset.base ??= hint.textContent;
            hint.textContent = problem || hint.dataset.base;
            hint.classList.toggle("is-bad", !!problem);
        }
        return problem;
    }
    document.querySelectorAll("input[data-format]").forEach((input) => {
        input.addEventListener("input", () => check(input));
        input.addEventListener("blur", () => check(input));
    });

    // Show the code as "123 456" while typing and keep digits only.
    code.addEventListener("input", () => {
        const digits = code.value.replace(/\D/g, "").slice(0, 6);
        code.value = digits.length > 3 ? digits.slice(0, 3) + " " + digits.slice(3) : digits;
    });

    // Stop double submits: show progress on the main button once the form is valid.
    form.addEventListener("submit", () => {
        const main = form.querySelector("button[type=submit]");
        if (!main || main.disabled || (window.jQuery && !window.jQuery(form).valid())) return;
        main.dataset.label = main.textContent;
        main.textContent = "Please wait…";
        main.classList.add("is-busy");
        setTimeout(() => { main.disabled = true; }, 0);
    });
    window.addEventListener("pageshow", () => {
        const main = form.querySelector("button[type=submit]");
        if (main && main.dataset.label) {
            main.disabled = false;
            main.textContent = main.dataset.label;
            main.classList.remove("is-busy");
        }
    });

    // After a code is requested, the server ignores new requests for 60 seconds,
    // so the button counts down and stays disabled until then.
    function startCooldown(seconds) {
        waiting = true;
        button.disabled = true;
        let left = seconds;
        button.textContent = "Resend in " + left + "s";
        const timer = setInterval(() => {
            left -= 1;
            if (left <= 0) {
                clearInterval(timer);
                waiting = false;
                button.disabled = false;
                button.textContent = "Resend code";
                return;
            }
            button.textContent = "Resend in " + left + "s";
        }, 1000);
    }

    button.addEventListener("click", async () => {
        const fields = button.form.elements;
        const identifier = (fields.namedItem("Input.Email") || fields.namedItem("Identifier")).value.trim();
        if (!identifier) {
            say("Enter your email or student number first.", "bad");
            return;
        }
        const idField = fields.namedItem("Input.Email") || fields.namedItem("Identifier");
        const problem = idField.dataset.format ? check(idField) : "";
        if (problem) {
            say(problem, "bad");
            idField.focus();
            return;
        }
        if (!["Student", "Faculty"].includes(button.dataset.accountType)) {
            say("Choose your account type again before requesting a code.", "bad");
            return;
        }
        button.disabled = true;
        button.textContent = "Sending…";
        say("Sending your code…");
        try {
            const result = await fetch(button.dataset.url, {
                method: "POST",
                body: new URLSearchParams({
                    identifier,
                    accountType: button.dataset.accountType,
                    purpose: button.dataset.purpose,
                    __RequestVerificationToken: fields.namedItem("__RequestVerificationToken").value
                })
            });
            say(result.ok ? await result.text() :
                result.status === 429 ? "Too many requests. Try again in a minute." :
                result.status === 400 ? (await result.text()).trim() || "Check your email address or refresh this page." :
                "Unable to send a code. Please contact the administrator.", result.ok ? "good" : "bad");
            if (result.ok || result.status === 429) {
                startCooldown(60);
            }
            if (result.ok) {
                code.focus();
                code.select();
            }
        } catch {
            say("Could not reach the server. Please try again.", "bad");
        } finally {
            if (!waiting) {
                button.disabled = false;
                button.textContent = label;
            }
        }
    });
})();
