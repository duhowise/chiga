// Sign-up email confirmation helper for the runtime smokes (CHIGA-D-140).
// Every smoke that opens a shop requests a code through the public onboarding
// email route, reads it from the dev mail sink and hands `ownerEmail` and
// `emailCode` to the onboarding body.

export async function signupEmailCode(call, base, email, shopName = 'Smoke shop') {
  const requested = await call(base, '/api/v1/public/onboarding/email', {
    method: 'POST',
    body: { email, shopName },
  });
  if (requested.status !== 200) {
    throw new Error(`onboarding email ${requested.status}: ${requested.text}`);
  }
  const sink = await call(base, '/api/v1/public/mail-sink');
  if (sink.status !== 200) {
    throw new Error(`mail sink ${sink.status}: ${sink.text}`);
  }
  const mails = sink.body?.mails ?? [];
  const mail = mails.find((item) => String(item.to).toLowerCase() === email.toLowerCase()
    && item.subject === 'Chiga · Verify email');
  const match = /(\d{6})/.exec(mail?.text ?? '');
  if (!match) {
    throw new Error(`no sign-up code mail for ${email}`);
  }
  return match[1];
}

export async function signupBody(base, call, body) {
  const login = String(body?.ownerLogin ?? '').trim().toLowerCase();
  const email = body?.ownerEmail ?? (login.includes('@') ? login : `owner@${body.shopCode}.test`);
  const code = await signupEmailCode(call, base, email, body?.shopName ?? 'Smoke shop');
  return { ...body, ownerEmail: email, emailCode: code };
}
