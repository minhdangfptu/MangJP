package javax.security.sasl;

import java.io.IOException;

public class SaslException extends IOException {
    private Throwable _exception;

    public SaslException() {
        super();
    }

    public SaslException(String detail) {
        super(detail);
    }

    public SaslException(String detail, Throwable ex) {
        super(detail);
        if (ex != null) {
            initCause(ex);
            _exception = ex;
        }
    }

    @Override
    public Throwable getCause() {
        return _exception != null ? _exception : super.getCause();
    }

    @Override
    public String toString() {
        String answer = super.toString();
        if (_exception != null && _exception != this) {
            answer += " [Caused by " + _exception.toString() + "]";
        }
        return answer;
    }
}
