(() => {
    const button = document.getElementById("sendCode");
    const status = document.getElementById("codeFeedback");
    button.addEventListener("click", async () => {
        const fields = button.form.elements;
        const identifier = (fields.namedItem("Input.Email") || fields.namedItem("Identifier")).value.trim();
        if (!identifier) {
            status.textContent = "Enter your email or student number first.";
            return;
        }
        button.disabled = true;
        status.textContent = "Requesting a code…";
        try {
            const result = await fetch(button.dataset.url, {
                method: "POST",
                body: new URLSearchParams({
                    identifier,
                    accountType: new URL(button.form.action).searchParams.get("accountType"),
                    purpose: button.dataset.purpose,
                    __RequestVerificationToken: fields.namedItem("__RequestVerificationToken").value
                })
            });
            status.textContent = result.ok ? await result.text() :
                result.status === 429 ? "Too many requests. Try again in a minute." :
                result.status === 400 ? "Check your email address or refresh this page." :
                "Unable to send a code. Please contact the administrator.";
            if (result.ok) document.getElementById("Code").value = "";
        } catch {
            status.textContent = "Could not reach the server. Please try again.";
        } finally {
            button.disabled = false;
        }
    });
})();
