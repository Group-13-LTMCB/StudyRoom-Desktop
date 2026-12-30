-- Migration 03_check_email_registered.sql
-- Kiểm tra trạng thái email trên Supabase Auth trước khi gửi OTP đăng ký
-- Trả về:
--   'registered'  : Email đã đăng ký tài khoản và đã xác nhận -> chặn gửi OTP
--   'unconfirmed' : Email đã tạo nhưng chưa xác minh OTP -> cho phép gửi lại OTP
--   'available'   : Email chưa tồn tại trên Supabase -> cho phép đăng ký mới

CREATE OR REPLACE FUNCTION public.check_email_status(
    p_email TEXT
)
RETURNS TEXT
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public, auth
AS $$
DECLARE
    v_clean_email TEXT;
    v_user_id UUID;
    v_confirmed_at TIMESTAMPTZ;
BEGIN
    v_clean_email := lower(trim(COALESCE(p_email, '')));
    IF v_clean_email = '' THEN
        RETURN 'available';
    END IF;

    SELECT id, email_confirmed_at
    INTO v_user_id, v_confirmed_at
    FROM auth.users
    WHERE lower(email) = v_clean_email
    ORDER BY created_at DESC
    LIMIT 1;

    IF v_user_id IS NULL THEN
        RETURN 'available';
    END IF;

    IF v_confirmed_at IS NOT NULL THEN
        RETURN 'registered';
    END IF;

    RETURN 'unconfirmed';
END;
$$;

REVOKE ALL ON FUNCTION public.check_email_status(TEXT) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.check_email_status(TEXT) TO anon, authenticated;
